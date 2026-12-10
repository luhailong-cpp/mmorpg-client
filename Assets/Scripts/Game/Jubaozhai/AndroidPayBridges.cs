#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Threading;
using Paymentpb;
using UnityEngine;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Jubaozhai
{
    // 安卓 App 的微信支付与支付宝。两家 SDK 都经反射调用,不在编译期依赖它们的库:
    // 打包时要带上微信 OpenSDK(com.tencent.mm.opensdk:wechat-sdk-android)与支付宝 SDK(com.alipay.sdk:alipaysdk-android),
    // 微信还要在应用包名下提供 wxapi.WXPayEntryActivity(付完靠它回到游戏)。SDK 的支付结果一律不取,回去等服务端的结论。

    /// <summary>微信支付(App):把服务端签好的 7 个参数原样填进 PayReq。</summary>
    public sealed class WechatAppPayBridge : PayBridge
    {
        public override void Launch(CreatePayIntentResponse intent, Action<PayLaunch> done)
        {
            var p = intent.WechatApp;
            if (p == null) { done(new PayLaunch { Error = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0220) }); return; }
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity == null) { done(new PayLaunch { Error = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0249) }); return; }
                using var factory = new AndroidJavaClass("com.tencent.mm.opensdk.openapi.WXAPIFactory");
                using var api = factory.CallStatic<AndroidJavaObject>("createWXAPI", activity, p.AppId, false);
                if (api == null) { done(new PayLaunch { Error = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0250) }); return; }
                api.Call<bool>("registerApp", p.AppId);
                using var request = new AndroidJavaObject("com.tencent.mm.opensdk.modelpay.PayReq");
                request.Set("appId", p.AppId); request.Set("partnerId", p.PartnerId); request.Set("prepayId", p.PrepayId);
                request.Set("packageValue", p.PackageValue); request.Set("nonceStr", p.NonceStr);
                request.Set("timeStamp", p.Timestamp); request.Set("sign", p.Sign);
                done(api.Call<bool>("sendReq", request) ? default : new PayLaunch { Error = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0251) });
            }
            catch (AndroidJavaException) { done(new PayLaunch { Error = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0252) }); }
            catch (Exception) { done(new PayLaunch { Error = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0253) }); }
        }
    }

    /// <summary>支付宝(App):PayTask.payV2 是阻塞调用,放后台线程,完成后回主线程。</summary>
    public sealed class AlipayAppPayBridge : PayBridge
    {
        public override void Launch(CreatePayIntentResponse intent, Action<PayLaunch> done)
        {
            string order = intent.AlipayApp?.OrderString ?? "";
            if (order.Length == 0) { done(new PayLaunch { Error = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0220) }); return; }
            var main = SynchronizationContext.Current; // Unity 主线程的上下文
            if (main == null) { done(new PayLaunch { Error = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0249) }); return; }
            new Thread(() =>
            {
                var result = default(PayLaunch);
                bool attached = false;
                try
                {
                    AndroidJNI.AttachCurrentThread();
                    attached = true;
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    if (activity == null) { result.Error = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0249); return; }
                    using var task = new AndroidJavaObject("com.alipay.sdk.app.PayTask", activity);
                    using var answer = task.Call<AndroidJavaObject>("payV2", order, true);
                }
                catch (AndroidJavaException) { result.Error = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0254); }
                catch (Exception) { result.Error = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0255); }
                finally
                {
                    if (attached)
                    {
                        try { AndroidJNI.DetachCurrentThread(); } catch (Exception) { }
                    }
                    main.Post(_ => done(result), null);
                }
            }) { IsBackground = true }.Start();
        }
    }
}
#endif
