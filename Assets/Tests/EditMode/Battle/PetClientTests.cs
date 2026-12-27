using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Game.Attribute;
using MmorpgClient.Game.Guild;
using MmorpgClient.Game.Pet;
using MmorpgClient.Net;
using NUnit.Framework;
using MmorpgClient.Table;

namespace MmorpgClient.Tests.EditMode.Battle
{
    /// <summary>
    /// <see cref="PetClient"/> 状态机用例(不经 Attach,避免污染单例)。
    ///
    /// 覆盖的是"客户端不能自作主张"这条契约:列表只由服务器给,写请求单飞,
    /// 断线作废,自动加点只回建议不改列表。与 <see cref="AttributeClientTests"/> 同构 ——
    /// 两边任何一边的口径改了,另一边的同名用例应该跟着改。
    /// </summary>
    public sealed class PetClientTests
    {
        // 服务端只发配置表行 ID；测试要的展示文字写进客户端配置表，每个用例结束还原。
        private static readonly TableRowOverlay TableText = new TableRowOverlay();

        [TearDown]
        public void RestoreTableText() => TableText.Restore();

        private FakeBattleTransport _net;
        private PetClient _client;

        private const ulong PetA = 900001UL;

        [SetUp]
        public void SetUp()
        {
            _net = new FakeBattleTransport();
            _client = new PetClient(_net);
        }

        private static PetListInfo MakeList(uint remaining = 5, uint allocated = 0, ulong activePetId = 0)
        {
            var list = new PetListInfo { ActivePetId = activePetId, MaxPets = 10 };
            var pet = new PetInfo
            {
                PetId = PetA,
                PetTableId = 6,
                Name = "绛铃",
                Level = 10,
                PoolId = 4,
                TotalPoints = remaining + allocated,
                RemainingPoints = remaining,
                Growth = 10500,
                IsActive = activePetId == PetA,
            };
            pet.Dimensions.Add(TableText.Describe(new PetDimensionInfo
            {
                DimensionId = 401, PoolId = 4,
                Allocated = allocated, Value = 10 + allocated, Aptitude = 11000,
            }, new AttributeDimensionTable { Id = 401, Name = "体质", Desc = "体质:提高宝宝气血上限和防御。" }));
            pet.Derived = new PetDerivedInfo { MaxHealth = 400, Health = 400, Defense = 12 };
            list.Pets.Add(pet);
            return list;
        }

        [Test]
        public void ListReadsAreSingleFlightAndCanRetryAfterFailure()
        {
            _client.RequestList();
            _client.RequestList();
            Assert.That(_net.CallsOf(MessageIds.GetPetList).Count, Is.EqualTo(1));
            Assert.That(_client.ListRequestPending, Is.True);
            _net.CallsOf(MessageIds.GetPetList)[0].FailWith("timeout");
            Assert.That(_client.ListRequestPending, Is.False);
            _client.RequestList();
            Assert.That(_net.CallsOf(MessageIds.GetPetList).Count, Is.EqualTo(2));
        }

        [Test]
        public void SquadSlotPriceChangedReloadsTheListForTheNewPrice()
        {
            _client.UnlockSquadPresetSlot(2, 70);
            var call = _net.CallsOf(MessageIds.UnlockPetSquadPresetSlot).Single();
            Assert.That(((UnlockPetSquadPresetSlotRequest)call.Request).ExpectedPriceDiamond, Is.EqualTo(70));
            call.Respond(new UnlockPetSquadPresetSlotResponse { ErrorMessage = new TipInfoMessage { Id = (uint)pet_error.KPetSquadPriceChanged } });
            Assert.That(_client.Busy, Is.False);
            Assert.That(_net.CallsOf(MessageIds.GetPetList).Count, Is.EqualTo(1), "不重拉的话,再点还是旧价,只会一直被拒");
        }

        [Test]
        public void SquadPresetIsSavedInOrderAndABadSlotNeverReachesTheServer()
        {
            string error = null;
            _client.OnError += message => error = message;
            _client.SaveSquadPreset(0, 0, new[] { PetA });
            _client.SaveSquadPreset(6, 0, new[] { PetA });
            Assert.That(_net.Calls, Is.Empty);
            Assert.That(error, Is.Not.Empty);

            _client.SaveSquadPreset(2, 3, new[] { PetA + 1, PetA }, summonFirst: true);
            var call = _net.CallsOf(MessageIds.SavePetSquadPreset).Single();
            var request = (SavePetSquadPresetRequest)call.Request;
            Assert.That(request.SlotId, Is.EqualTo(2u));
            Assert.That(request.Tag, Is.EqualTo(3u));
            Assert.That(request.SummonFirst, Is.True);
            Assert.That(request.PetIds, Is.EqualTo(new[] { PetA + 1, PetA }), "第一只就是首发,顺序不能变");
            call.Respond(new SavePetSquadPresetResponse { Pets = MakeList(activePetId: PetA) });
            Assert.That(_client.Busy, Is.False);
            Assert.That(_client.Pets.ActivePetId, Is.EqualTo(PetA));
        }

        private void OpenShop(ulong sequence = 7, ulong price = 500, ulong gold = 1000)
        {
            _net.PushNotify(MessageIds.NotifyPetListChanged, new PetListChangedS2C { Pets = MakeList() });
            _client.RequestShop();
            var response = new GetPetShopResponse { Gold = gold, NextPurchaseSequence = sequence };
            response.Offers.Add(TableText.Describe(new PetShopOffer { PetTableId = 6, PriceGold = price }, new PetTable { Id = 6, Name = "绛铃" }));
            _net.CallsOf(MessageIds.GetPetShop).Last().Respond(response);
        }

        [Test]
        public void PurchaseTimeoutRetriesOriginalSequenceAndPriceAfterRefresh()
        {
            OpenShop();
            _client.BuyPet(6, 500);
            var first = _net.CallsOf(MessageIds.BuyPet).Single();
            _client.BuyPet(6, 500);
            Assert.That(_net.CallsOf(MessageIds.BuyPet).Count, Is.EqualTo(1));
            first.FailWith("timeout");
            Assert.That(_client.HasPendingPurchase, Is.True);
            OpenShop(sequence: 8, price: 600);
            _client.RetryPurchase();
            var retry = _net.CallsOf(MessageIds.BuyPet).Last();
            Assert.That(retry.Request, Is.EqualTo(first.Request));
            ulong purchased = 0;
            _client.OnPurchased += id => purchased = id;
            retry.Respond(new BuyPetResponse { Pets = MakeList(), PetId = PetA, Gold = 500, NextPurchaseSequence = 8 });
            Assert.That(purchased, Is.EqualTo(PetA));
            Assert.That(_client.HasPendingPurchase, Is.False);
            Assert.That(_client.Shop.Gold, Is.EqualTo(500));
            Assert.That(_client.Shop.NextPurchaseSequence, Is.EqualTo(8));
        }

        [Test]
        public void ShopRejectsUnavailableOffersFullRosterAndChangedQuoteBeforeSending()
        {
            OpenShop();
            _client.BuyPet(99, 500);
            _client.BuyPet(6, 499);
            _client.Pets.MaxPets = (uint)_client.Pets.Pets.Count;
            _client.BuyPet(6, 500);
            Assert.That(_net.CallsOf(MessageIds.BuyPet), Is.Empty);
            Assert.That(_client.Busy, Is.False);
        }

        [Test]
        public void PurchaseDisconnectIgnoresOldResponseAndRetryKeepsOriginalRequest()
        {
            OpenShop();
            _client.BuyPet(6, 500);
            var old = _net.CallsOf(MessageIds.BuyPet).Single();
            _net.RaiseDisconnected();
            old.Respond(new BuyPetResponse { Pets = MakeList(), PetId = PetA, NextPurchaseSequence = 8 });
            Assert.That(_client.Shop, Is.Null);
            Assert.That(_client.Pets, Is.Null);
            OpenShop();
            _client.RetryPurchase();
            Assert.That(_net.CallsOf(MessageIds.BuyPet).Last().Request, Is.EqualTo(old.Request));
            old.FailWith("stale failure");
            Assert.That(_client.Busy, Is.True);
        }

        [Test]
        public void GrantRequiresAuthoritativeListAndIgnoresResponseAfterDisconnect()
        {
            _client.GmGrantPet(8);
            Assert.That(_net.Calls, Is.Empty);
            _net.PushNotify(MessageIds.NotifyPetListChanged, new PetListChangedS2C { Pets = MakeList() });
            _client.GmGrantPet(8);
            var old = _net.CallsOf(MessageIds.GmGrantPet).Single();
            Assert.That(((GmGrantPetRequest)old.Request).PetTableId, Is.EqualTo(8));
            _net.RaiseDisconnected();
            old.Respond(new GmGrantPetResponse { Pets = MakeList(activePetId: PetA) });
            Assert.That(_client.HasList, Is.False);
            Assert.That(_client.Busy, Is.False);

            _net.PushNotify(MessageIds.NotifyPetListChanged, new PetListChangedS2C { Pets = MakeList() });
            _client.GmGrantPet(6);
            old.FailWith("late timeout");
            Assert.That(_client.Busy, Is.True, "A stale failure cannot unlock the newer request.");
            _net.CallsOf(MessageIds.GmGrantPet)[1].Respond(new GmGrantPetResponse { Pets = MakeList() });
            Assert.That(_client.Busy, Is.False);
        }

        [Test]
        public void LateListCannotRestorePetAfterDisconnectOrReplaceNewerSummonState()
        {
            _client.RequestList();
            var old = _net.CallsOf(MessageIds.GetPetList)[0];
            _net.RaiseDisconnected();
            old.Respond(new GetPetListResponse { Pets = MakeList(activePetId: PetA) });
            Assert.That(_client.HasList, Is.False);
            _client.RequestList();
            var stale = _net.CallsOf(MessageIds.GetPetList)[1];
            _net.PushNotify(MessageIds.NotifyPetListChanged, new PetListChangedS2C { Pets = MakeList(activePetId: PetA) });
            stale.Respond(new GetPetListResponse { Pets = MakeList() });
            Assert.That(_client.Pets.ActivePetId, Is.EqualTo(PetA));
        }

        [Test]
        public void RequestListAppliesServerList()
        {
            PetListInfo received = null;
            _client.OnList += l => received = l;

            _client.RequestList();
            var call = _net.CallsOf(MessageIds.GetPetList);
            Assert.That(call, Has.Count.EqualTo(1));

            call[0].Respond(new GetPetListResponse { Pets = MakeList() });

            Assert.That(received, Is.Not.Null);
            Assert.That(_client.HasList, Is.True);
            Assert.That(_client.Pets.Pets[0].RemainingPoints, Is.EqualTo(5u));
        }

        [Test]
        public void AllocateSendsTargetValuesAndAppliesReturnedList()
        {
            _client.Allocate(PetA, new Dictionary<uint, uint> { { 401, 3 } });

            var call = _net.CallsOf(MessageIds.AllocatePetPoints);
            Assert.That(call, Has.Count.EqualTo(1));
            var request = (AllocatePetPointsRequest)call[0].Request;
            Assert.That(request.PetId, Is.EqualTo(PetA));
            // 目标值语义:发的是"最终应为 3",不是"+3"
            Assert.That(request.Allocated[401], Is.EqualTo(3u));
            Assert.That(_client.Busy, Is.True);

            call[0].Respond(new AllocatePetPointsResponse { Pets = MakeList(2, 3) });

            Assert.That(_client.Busy, Is.False);
            Assert.That(_client.Pets.Pets[0].Dimensions[0].Allocated, Is.EqualTo(3u));
        }

        [Test]
        public void SecondWriteIsRejectedWhileFirstIsInFlight()
        {
            string error = null;
            _client.OnError += e => error = e;

            _client.Allocate(PetA, new Dictionary<uint, uint> { { 401, 1 } });
            _client.ResetPoints(PetA);

            Assert.That(_net.CallsOf(MessageIds.ResetPetPoints), Is.Empty);
            Assert.That(error, Is.Not.Null);
        }

        [Test]
        public void EmptyAllocationIsRejectedLocallyWithoutNetworkCall()
        {
            _client.Allocate(PetA, new Dictionary<uint, uint>());

            Assert.That(_net.CallsOf(MessageIds.AllocatePetPoints), Is.Empty);
            Assert.That(_client.Busy, Is.False);
        }

        [Test]
        public void AutoAllocateReturnsSuggestionWithoutTouchingListOrBusy()
        {
            _client.RequestList();
            _net.CallsOf(MessageIds.GetPetList)[0].Respond(new GetPetListResponse { Pets = MakeList() });

            ulong suggestedPet = 0;
            IReadOnlyDictionary<uint, uint> suggestion = null;
            _client.OnAutoSuggestion += (petId, map) => { suggestedPet = petId; suggestion = map; };

            _client.AutoAllocate(PetA);
            Assert.That(_client.Busy, Is.False, "自动加点只算不落,不该占用写请求名额");

            var response = new AutoAllocatePetPointsResponse { PetId = PetA };
            response.Suggested[401] = 5;
            _net.CallsOf(MessageIds.AutoAllocatePetPoints)[0].Respond(response);

            Assert.That(suggestedPet, Is.EqualTo(PetA));
            Assert.That(suggestion[401], Is.EqualTo(5u));
            // 建议不是权威:列表仍是服务器上次给的那份
            Assert.That(_client.Pets.Pets[0].Dimensions[0].Allocated, Is.EqualTo(0u));
        }

        [Test]
        public void SummonAndRecallApplyReturnedList()
        {
            _client.Summon(PetA);
            var summon = _net.CallsOf(MessageIds.SummonPet);
            Assert.That(summon, Has.Count.EqualTo(1));
            Assert.That(((SummonPetRequest)summon[0].Request).PetId, Is.EqualTo(PetA));
            summon[0].Respond(new SummonPetResponse { Pets = MakeList(5, 0, PetA) });
            Assert.That(_client.Pets.ActivePetId, Is.EqualTo(PetA));
            Assert.That(_client.Pets.Pets[0].IsActive, Is.True);

            _client.Recall();
            var recall = _net.CallsOf(MessageIds.RecallPet);
            Assert.That(recall, Has.Count.EqualTo(1));
            recall[0].Respond(new RecallPetResponse { Pets = MakeList() });
            Assert.That(_client.Pets.ActivePetId, Is.EqualTo(0UL));
        }

        [Test]
        public void ServerPushReplacesList()
        {
            _client.RequestList();
            _net.CallsOf(MessageIds.GetPetList)[0].Respond(new GetPetListResponse { Pets = MakeList() });

            _net.PushNotify(MessageIds.NotifyPetListChanged,
                new PetListChangedS2C { Pets = MakeList(9, 1) });

            Assert.That(_client.Pets.Pets[0].RemainingPoints, Is.EqualTo(9u));
            Assert.That(_client.Pets.Pets[0].Dimensions[0].Allocated, Is.EqualTo(1u));
        }

        [Test]
        public void DisconnectDropsListAndInFlightWrite()
        {
            _client.RequestList();
            _net.CallsOf(MessageIds.GetPetList)[0].Respond(new GetPetListResponse { Pets = MakeList() });
            _client.Allocate(PetA, new Dictionary<uint, uint> { { 401, 1 } });
            Assert.That(_client.Busy, Is.True);

            _net.RaiseDisconnected();

            Assert.That(_client.HasList, Is.False);
            Assert.That(_client.Busy, Is.False);
        }

        [Test]
        public void TipInResponseBodyIsRejectionKeepsListAndClearsBusy()
        {
            // 服务端拒绝码放在响应体 error_message(信封 error_message 为空 → 走 onResponse 而不是 onError)
            _client.RequestList();
            _net.CallsOf(MessageIds.GetPetList)[0].Respond(new GetPetListResponse { Pets = MakeList() });
            string error = null;
            _client.OnError += e => error = e;

            _client.Allocate(PetA, new Dictionary<uint, uint> { { 401, 3 } });
            _net.CallsOf(MessageIds.AllocatePetPoints)[0].Respond(
                new AllocatePetPointsResponse { ErrorMessage = new TipInfoMessage { Id = 26010 } });

            Assert.That(_client.Busy, Is.False);
            Assert.That(error, Does.Contain("不能减少"));
            // 旧列表保留,没有被 null 列表冲掉
            Assert.That(_client.HasList, Is.True);
            Assert.That(_client.Pets.Pets[0].Dimensions[0].Allocated, Is.EqualTo(0u));
        }

        [Test]
        public void SummonTipInBodySurfacesPetErrorText()
        {
            string error = null;
            _client.OnError += e => error = e;

            _client.Summon(PetA);
            _net.CallsOf(MessageIds.SummonPet)[0].Respond(
                new SummonPetResponse { ErrorMessage = new TipInfoMessage { Id = 26004 } });

            Assert.That(_client.Busy, Is.False);
            Assert.That(error, Does.Contain("已经在出战中"));
        }

        [Test]
        public void NotReadyTransportRejectsBeforeSending()
        {
            _net.IsReady = false;
            string error = null;
            _client.OnError += e => error = e;

            _client.RequestList();
            _client.Allocate(PetA, new Dictionary<uint, uint> { { 401, 1 } });

            Assert.That(_net.Calls, Is.Empty);
            Assert.That(error, Is.Not.Null);
        }

        [Test]
        public void ResetClearsStaleListShopSequenceAndIgnoresPreResetReplies()
        {
            string error = null;
            _client.OnError += e => error = e;
            OpenShop(sequence: 7);
            _client.Summon(PetA);
            var summon = _net.CallsOf(MessageIds.SummonPet).Single();
            Assert.That(_client.HasList, Is.True);
            Assert.That(_client.Shop.NextPurchaseSequence, Is.EqualTo(7UL));
            Assert.That(_client.Busy, Is.True);

            // 静默重连 / 跨区重定向不触发 Disconnected,由宿主直接 Reset。
            _client.Reset();
            Assert.That(_client.HasList, Is.False);
            Assert.That(_client.Shop, Is.Null);
            Assert.That(_client.ListRequestPending, Is.False);
            Assert.That(_client.Busy, Is.False);

            // Reset 之前的迟到回包与失败回调不得恢复旧列表或弹错。
            summon.Respond(new SummonPetResponse { Pets = MakeList(activePetId: PetA) });
            summon.FailWith("disconnected");
            Assert.That(_client.HasList, Is.False);
            Assert.That(error, Is.Null);
        }

        [Test]
        public void SharedAssetChannelTipsMatchAttributeClientAndFallbackForUnknown()
        {
            uint[] codes =
            {
                GuildAssetReasons.CurrencyInsufficient,
                GuildAssetReasons.BagFull,
                GuildAssetReasons.InBattle,
                GuildAssetReasons.Frozen,
                GuildAssetReasons.InvalidBundle,
                GuildAssetReasons.Blocked,
                GuildAssetReasons.PlayerNotHere,
                GuildAssetReasons.PartialApplied,
                GuildAssetReasons.AuthFailed,
            };
            foreach (uint code in codes)
            {
                var tip = new TipInfoMessage { Id = code };
                string petText = PetClient.DescribeTip("操作", tip);
                string attrText = AttributeClient.DescribeTip("操作", tip);
                Assert.That(petText, Is.EqualTo(attrText), $"asset tip {code} 应由共享文案函数返回一致结果");
                Assert.That(petText, Does.Not.Contain($"tip={code}"));
            }
            Assert.That(PetClient.DescribeTip("操作", new TipInfoMessage { Id = 27999 }), Is.EqualTo("操作:tip=27999"));
        }
    }
}
