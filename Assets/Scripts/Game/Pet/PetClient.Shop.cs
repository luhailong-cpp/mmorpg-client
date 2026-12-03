using System;
using MmorpgClient.Net;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Pet
{
    public sealed partial class PetClient
    {
        public GetPetShopResponse Shop { get; private set; }
        public bool ShopRequestPending { get; private set; }
        public bool HasPendingPurchase => _pendingPurchase != null && _purchasePlayerId == MyPlayerId;
        public event Action OnShopChanged;
        public event Action<ulong> OnPurchased;

        private int _shopRequestVersion;
        private int _purchaseRequestVersion;
        private BuyPetRequest _pendingPurchase;
        private ulong _purchasePlayerId;

        public void RequestShop()
        {
            if (!IsReady) { OnError?.Invoke(UiText.Get(UiTextIds.GAME_PET_0065)); return; }
            if (ShopRequestPending || Busy) return;
            if (_pendingPurchase != null && _purchasePlayerId != MyPlayerId) _pendingPurchase = null;
            int version = ++_shopRequestVersion;
            ShopRequestPending = true;
            _net.Call(MessageIds.GetPetShop, new GetPetShopRequest(), GetPetShopResponse.Parser,
                response =>
                {
                    if (version != _shopRequestVersion) return;
                    ShopRequestPending = false;
                    if (HasTip(response.ErrorMessage))
                    {
                        OnError?.Invoke(DescribeTip(UiText.Get(UiTextIds.GAME_PET_0066), response.ErrorMessage));
                        OnShopChanged?.Invoke();
                        return;
                    }
                    Shop = response;
                    OnShopChanged?.Invoke();
                },
                error =>
                {
                    if (version != _shopRequestVersion) return;
                    ShopRequestPending = false;
                    OnError?.Invoke(error);
                    OnShopChanged?.Invoke();
                });
            OnShopChanged?.Invoke();
        }

        public PetShopOffer FindShopOffer(uint petTableId)
        {
            if (Shop == null) return null;
            foreach (var offer in Shop.Offers)
                if (offer.PetTableId == petTableId) return offer;
            return null;
        }

        public string PurchaseBlockedReason(uint petTableId)
        {
            if (!IsReady) return UiText.Get(UiTextIds.GAME_ATTRIBUTE_0038);
            if (CultivationWritesBlocked) return CultivationLockedMessage;
            if (Busy) return UiText.Get(UiTextIds.GAME_PET_0067);
            if (HasPendingPurchase) return UiText.Get(UiTextIds.GAME_PET_0068);
            if (Shop == null || ShopRequestPending) return UiText.Get(UiTextIds.GAME_PET_0069);
            var offer = FindShopOffer(petTableId);
            if (offer == null || offer.PriceGold == 0) return UiText.Get(UiTextIds.GAME_PET_0070);
            if (!HasList) return UiText.Get(UiTextIds.GAME_PET_0039);
            if (Pets.Pets.Count >= Pets.MaxPets) return UiText.Get(UiTextIds.GAME_PET_0004);
            if (Shop.Gold < offer.PriceGold) return UiText.Get(UiTextIds.GAME_ATTRIBUTE_0022);
            if (Shop.NextPurchaseSequence == 0) return UiText.Get(UiTextIds.GAME_PET_0071);
            return null;
        }

        public void BuyPet(uint petTableId, ulong displayedPrice)
        {
            string reason = PurchaseBlockedReason(petTableId);
            if (reason != null) { OnError?.Invoke(reason); return; }
            if (FindShopOffer(petTableId).PriceGold != displayedPrice)
            {
                OnError?.Invoke(UiText.Get(UiTextIds.GAME_PET_0072));
                return;
            }
            _pendingPurchase = new BuyPetRequest
            {
                PetTableId = petTableId,
                PurchaseSequence = Shop.NextPurchaseSequence,
                PriceGold = displayedPrice,
            };
            _purchasePlayerId = MyPlayerId;
            RetryPurchase();
        }

        // 超时后保留原序号、种类与报价，重试只能确认同一笔购买。
        public void RetryPurchase()
        {
            if (_pendingPurchase == null || _purchasePlayerId != MyPlayerId) return;
            if (!BeginWrite(null)) return;
            int version = ++_purchaseRequestVersion;
            ++_shopRequestVersion;
            ShopRequestPending = false;
            _net.Call(MessageIds.BuyPet, _pendingPurchase.Clone(), BuyPetResponse.Parser,
                response =>
                {
                    if (version != _purchaseRequestVersion) return;
                    _pendingPurchase = null;
                    if (HasTip(response.ErrorMessage))
                    {
                        FailWrite(DescribeTip(UiText.Get(UiTextIds.GAME_PET_0073), response.ErrorMessage));
                        RequestShop();
                        return;
                    }
                    if (Shop != null)
                    {
                        Shop.Gold = response.Gold;
                        Shop.NextPurchaseSequence = response.NextPurchaseSequence;
                    }
                    CompleteWrite(UiText.Get(UiTextIds.GAME_PET_0073), response.ErrorMessage, response.Pets);
                    if (response.Pets != null && response.PetId != 0) OnPurchased?.Invoke(response.PetId);
                    OnShopChanged?.Invoke();
                },
                error =>
                {
                    if (version != _purchaseRequestVersion) return;
                    FailWrite(UiText.Get(UiTextIds.GAME_PET_0074) + error);
                    OnShopChanged?.Invoke();
                });
        }

        private void InvalidateShop()
        {
            ++_shopRequestVersion;
            ++_purchaseRequestVersion;
            ShopRequestPending = false;
            Shop = null;
            OnShopChanged?.Invoke();
        }
    }
}
