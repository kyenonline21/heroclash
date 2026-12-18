using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
#if UNITY_WSA && !UNITY_EDITOR && ENABLE_WINMD_SUPPORT
using Windows.Services.Store;
#endif

public static class UwpMonetization
{
	[Serializable]
	public class ProductConfig
	{
		public int shopId;
		public string offerToken;
		public string storeId;
	}

	[Serializable]
	public class Settings
	{
		public ProductConfig[] products;
		public string vungleAppId;
		public string chestTimePlacement;
		public string battleDoublePlacement;
		public bool privacyConfigured;
		public bool childDirected;
	}

	private static Settings settings;
	public static Settings Config
	{
		get
		{
			if (settings == null)
			{
				TextAsset asset = Resources.Load<TextAsset>("UwpMonetization");
				if (asset == null)
				{
					throw new InvalidOperationException("Missing UwpMonetization resource.");
				}
				settings = JsonUtility.FromJson<Settings>(asset.text);
			}
			return settings;
		}
	}

	public static bool IsPlatform
	{
		get
		{
#if UNITY_WSA && !UNITY_EDITOR && ENABLE_WINMD_SUPPORT
			return true;
#else
			return false;
#endif
		}
	}

	public static async Task<JSONObject> Api(string operation, Dictionary<string, object> fields = null)
	{
		Dictionary<string, object> request = fields ?? new Dictionary<string, object>();
		request["pg"] = operation;
		request["gsn"] = NetDataMgr.Instance.MyGsn_;
#if UNITY_WSA && !UNITY_EDITOR && ENABLE_WINMD_SUPPORT
		if (operation.StartsWith("store_", StringComparison.Ordinal)) request["uwp_client"] = "1";
#endif
		TaskCompletionSource<JSONObject> completion = new TaskCompletionSource<JSONObject>();
		ServerConnectMgr.Instance.WebAPI(request, (ok, response) =>
		{
			if (!ok || response == null)
			{
				completion.TrySetException(new InvalidOperationException("Cannot reach the server. Retry when connected."));
			}
			else if (response["result"].str != "success")
			{
				completion.TrySetException(new InvalidOperationException(response["data"]["message"].str));
			}
			else
			{
				completion.TrySetResult(response["data"]);
			}
		});
		if (await Task.WhenAny(completion.Task, Task.Delay(45000)) != completion.Task)
		{
			throw new TimeoutException("Server request timed out. A pending purchase/reward is not lost; reconnect and reopen the shop/lobby.");
		}
		return await completion.Task;
	}

	public static void Report(Exception error)
	{
		Debug.LogWarning("UWP monetization: " + error.Message);
		SystemMsg.show_msg(error.Message, MsgTy.kOK);
	}
}

public static class UwpStore
{
	private static readonly Dictionary<int, string> prices = new Dictionary<int, string>();
	private static Task initialization;
	private static bool busy;
	public static bool IsBusy { get { return busy; } }
	public static int CatalogVersion { get; private set; }
	public static string Price(int shopId)
	{
		return prices.TryGetValue(shopId, out string value) ? value : "--";
	}

	public static async void Initialize()
	{
		if (!UwpMonetization.IsPlatform || !ServerConnectMgr.Instance.UseLocalServer)
		{
			return;
		}
		try
		{
			await EnsureInitialized();
		}
		catch (Exception error)
		{
			Debug.LogWarning("UWP Store initialization: " + error.Message);
		}
	}

	private static async Task EnsureInitialized()
	{
		if (initialization == null)
		{
			initialization = LoadCatalog();
		}
		try
		{
			await initialization;
		}
		catch
		{
			initialization = null;
			throw;
		}
	}

	private static async Task LoadCatalog()
	{
		JSONObject catalog = await UwpMonetization.Api("store_catalog");
		if (catalog["store_enabled"].str != "1" || catalog["products"].Count <= 0)
		{
			throw new InvalidOperationException("Microsoft Store products or fulfillment mode have not been configured.");
		}
#if UNITY_WSA && !UNITY_EDITOR && ENABLE_WINMD_SUPPORT
		clientFulfillment = catalog.GetField("client_fulfillment")?.str == "1";
		await OnStoreUI(async () =>
		{
			StoreProductQueryResult result = await StoreContext.GetDefault().GetAssociatedStoreProductsAsync(new[] { "Consumable" });
			if (result.ExtendedError != null)
			{
				throw new InvalidOperationException("Cannot load Microsoft Store products. Check Store association and sign-in.");
			}
			products.Clear();
			prices.Clear();
			foreach (JSONObject item in catalog["products"].list)
			{
				int id = int.Parse(item["product_id"].str);
				string storeId = item["store_id"].str;
				foreach (StoreProduct product in result.Products.Values)
				{
					if (product.StoreId == storeId)
					{
						products.Add(id, product);
						prices.Add(id, product.Price.FormattedPrice);
						break;
					}
				}
			}
			return true;
		});
#endif
		CatalogVersion++;
	}

	public static async void Purchase(int shopId, Action<bool, JSONObject> callback)
	{
		if (busy)
		{
			SystemMsg.show_msg("Another Store operation is still running.", MsgTy.kOK);
			return;
		}
		busy = true;
		JSONObject response = null;
		try
		{
			if (!UwpMonetization.IsPlatform || !ServerConnectMgr.Instance.UseLocalServer)
			{
				throw new InvalidOperationException("Microsoft Store purchases require the configured UWP build.");
			}
			await EnsureInitialized();
#if UNITY_WSA && !UNITY_EDITOR && ENABLE_WINMD_SUPPORT
			if (!products.TryGetValue(shopId, out StoreProduct product))
			{
				throw new InvalidOperationException("This pack is not available in Microsoft Store.");
			}
			JSONObject intent = await UwpMonetization.Api("store_begin", new Dictionary<string, object> { { "product_id", shopId } });
			if (intent["store_id"].str != product.StoreId)
				throw new InvalidOperationException("Microsoft Store product changed. Restart the game.");
			string userKey = clientFulfillment ? null : await CustomerKey();
			if (intent["fulfillment_started"].str != "1" && await Balance(product.StoreId) == 0)
			{
				StorePurchaseResult purchase = await OnStoreUI(async () => await product.RequestPurchaseAsync());
				if (purchase.Status == StorePurchaseStatus.NotPurchased)
				{
					return;
				}
				if (purchase.Status != StorePurchaseStatus.Succeeded &&
					(purchase.Status != StorePurchaseStatus.AlreadyPurchased || await Balance(product.StoreId) == 0))
				{
					throw new InvalidOperationException("Microsoft Store purchase failed: " + purchase.Status + ". Retry this pack when connected.");
				}
			}
			SystemMsg.show_wait_msg(true);
			JSONObject granted = await Redeem(intent, userKey);
			response = new JSONObject();
			response.AddField("result", "success");
			response.AddField("data", granted);
#endif
		}
		catch (Exception error)
		{
			UwpMonetization.Report(error);
		}
		finally
		{
			busy = false;
			SystemMsg.show_wait_msg(false);
		}
		if (response != null)
		{
			callback?.Invoke(true, response);
		}
	}

	public static async void Recover()
	{
		if (busy || !UwpMonetization.IsPlatform || !ServerConnectMgr.Instance.UseLocalServer)
		{
			return;
		}
		busy = true;
		try
		{
			await EnsureInitialized();
#if UNITY_WSA && !UNITY_EDITOR && ENABLE_WINMD_SUPPORT
			JSONObject pending = await UwpMonetization.Api("store_pending");
			for (int index = 0; index < pending["list"].Count; index++)
			{
				JSONObject intent = pending["list"][index];
				if (intent["fulfillment_started"].str == "1" || await Balance(intent["store_id"].str) > 0)
				{
					// A consume may have succeeded before the server saved the grant.
					// Retrying the same tracking ID is safe even when Store balance is now zero.
					await Redeem(intent);
				}
			}
			foreach (KeyValuePair<int, StoreProduct> item in products)
			{
				ulong balance = await Balance(item.Value.StoreId);
				for (ulong i = 0; i < balance; i++)
				{
					JSONObject intent = await UwpMonetization.Api("store_begin",
						new Dictionary<string, object> { { "product_id", item.Key } });
					await Redeem(intent);
				}
			}
#endif
		}
		catch (Exception error)
		{
			UwpMonetization.Report(error);
		}
		finally
		{
			busy = false;
		}
	}

#if UNITY_WSA && !UNITY_EDITOR && ENABLE_WINMD_SUPPORT
	private static bool clientFulfillment;
	private static readonly Dictionary<int, StoreProduct> products = new Dictionary<int, StoreProduct>();

	private static Task<T> OnStoreUI<T>(Func<Task<T>> action)
	{
		TaskCompletionSource<T> completion = new TaskCompletionSource<T>();
		UnityEngine.WSA.Application.InvokeOnUIThread(async () =>
		{
			try
			{
				completion.SetResult(await action());
			}
			catch (Exception error)
			{
				completion.SetException(error);
			}
		}, false);
		return completion.Task;
	}

	private static Task<ulong> Balance(string storeId)
	{
		return OnStoreUI(async () =>
		{
			StoreConsumableResult result = await StoreContext.GetDefault().GetConsumableBalanceRemainingAsync(storeId);
			if (result.ExtendedError != null || result.Status != StoreConsumableStatus.Succeeded)
			{
				throw new InvalidOperationException("Cannot check pending Microsoft Store balance: " + result.Status);
			}
			return (ulong)result.BalanceRemaining;
		});
	}

	private static async Task<string> CustomerKey()
	{
		string gsn = NetDataMgr.Instance.MyGsn_;
		JSONObject identity = await UwpMonetization.Api("store_identity");
		string userKey = await OnStoreUI(async () => await StoreContext.GetDefault().GetCustomerCollectionsIdAsync(
			identity["service_ticket"].str, identity["publisher_user_id"].str));
		if (string.IsNullOrEmpty(userKey) || NetDataMgr.Instance.MyGsn_ != gsn)
		{
			throw new InvalidOperationException("Store sign-in or game account changed. Restart before recovering your purchase.");
		}
		return userKey;
	}

	private static async Task<JSONObject> Redeem(JSONObject intent, string userKey = null)
	{
		string gsn = NetDataMgr.Instance.MyGsn_;
		string id = intent["intent_id"].str;
		var fields = new Dictionary<string, object> { { "intent_id", id } };
		if (clientFulfillment)
		{
			string storeId = intent["store_id"].str;
			Guid trackingId = Guid.Parse(id);
			fields["store_id"] = storeId;
			if (intent["fulfillment_started"].str != "1")
			{
				fields["fulfillment"] = "prepare";
				await UwpMonetization.Api("store_redeem", new Dictionary<string, object>(fields));
			}
			if (NetDataMgr.Instance.MyGsn_ != gsn) throw new InvalidOperationException("Game account changed.");
			// Retrying the same Store ID and tracking ID does not consume a second unit.
			var result = await OnStoreUI(async () => await StoreContext.GetDefault()
				.ReportConsumableFulfillmentAsync(storeId, 1, trackingId));
			if (result.ExtendedError != null || result.Status != StoreConsumableStatus.Succeeded || result.TrackingId != trackingId)
				throw new InvalidOperationException("Microsoft Store fulfillment pending: " + result.Status + ". Reopen the shop to retry.");
			fields["fulfillment"] = "succeeded";
		}
		else
		{
			fields["user_key"] = userKey ?? await CustomerKey();
		}
		if (NetDataMgr.Instance.MyGsn_ != gsn) throw new InvalidOperationException("Game account changed.");
		JSONObject granted = await UwpMonetization.Api("store_redeem", fields);
		if (NetDataMgr.Instance.MyGsn_ != gsn) throw new InvalidOperationException("Game account changed.");
		NetDataMgr.Instance.MyUserInfo_.jewel_ = long.Parse(granted["remain_value"].str);
		if (OutGameMgr_Temp.inst_ != null)
		{
			OutGameMgr_Temp.inst_.ui_top_hud.update_title_info();
		}
		return granted;
	}
#endif
}

public static class UwpRewardedAds
{
	private static bool initialized;
	private static bool initializing;
	private static bool busy;
	public static bool IsBusy { get { return busy; } }
	// private static Action<string, AdFinishedEventArgs> finished;
	private static string errorMessage;

	public static bool CanShow(string kind)
	{
		// if (!UwpMonetization.IsPlatform || !initialized || busy)
		// {
		// 	return false;
		// }
		// string placement = kind == "chest_time" ? UwpMonetization.Config.chestTimePlacement
		// 	: UwpMonetization.Config.battleDoublePlacement;
		// return Vungle.isAdvertAvailable(placement);
		return false;
	}

	public static async void Initialize()
	{
		// if (!UwpMonetization.IsPlatform || !ServerConnectMgr.Instance.UseLocalServer || initialized || initializing)
		// {
		// 	return;
		// }
		// UwpMonetization.Settings config = UwpMonetization.Config;
		// if (!config.privacyConfigured || string.IsNullOrEmpty(config.vungleAppId)
		// 	|| string.IsNullOrEmpty(config.chestTimePlacement) || string.IsNullOrEmpty(config.battleDoublePlacement))
		// {
		// 	Debug.LogWarning("Vungle UWP is disabled: configure app ID, placements and privacy settings.");
		// 	return;
		// }
		// try
		// {
		// 	initializing = true;
		// 	JSONObject catalog = await UwpMonetization.Api("store_catalog");
		// 	if (catalog["ads_enabled"].str != "1")
		// 	{
		// 		initializing = false;
		// 		Debug.LogWarning("Vungle server verification is not configured.");
		// 		return;
		// 	}
		// 	Vungle.onInitializeEvent -= OnInitialized;
		// 	Vungle.onErrorEvent -= OnError;
		// 	Vungle.onInitializeEvent += OnInitialized;
		// 	Vungle.onErrorEvent += OnError;
		// 	Vungle.EnableHardwareIdPrivacy(true);
		// 	Vungle.updateCCPAStatus(Vungle.Consent.Denied);
		// 	Vungle.updateCoppaStatus(config.childDirected);
		// 	Vungle.init(config.vungleAppId);
		// }
		// catch (Exception error)
		// {
		// 	initializing = false;
		// 	Debug.LogWarning("Vungle initialization failed: " + error.Message);
		// }
	}

	private static void OnInitialized()
	{
		// initialized = true;
		// initializing = false;
		// Vungle.updateConsentStatus(Vungle.Consent.Denied, "1.0");
		// Vungle.loadAd(UwpMonetization.Config.chestTimePlacement);
		// Vungle.loadAd(UwpMonetization.Config.battleDoublePlacement);
	}

	private static void OnError(string message)
	{
		if (!initialized) initializing = false;
		errorMessage = message;
		Debug.LogWarning("Vungle UWP: " + message);
	}

	public static void Show(string kind, Dictionary<string, object> target, Action<JSONObject> onReward, Action onFinished)
	{
		// if (!CanShow(kind))
		// {
		// 	SystemMsg.show_msg("Rewarded video is not available. Check Vungle configuration or try again later.", MsgTy.kOK);
		// 	onFinished?.Invoke();
		// 	return;
		// }
		// busy = true;
		// GOS_AppHelper.Instance.StartCoroutine(ShowRoutine(kind, target, onReward, onFinished));
	}

	// private static IEnumerator ShowRoutine(string kind, Dictionary<string, object> target, Action<JSONObject> onReward, Action onFinished)
	// {
	// 	string placement = null;
	// 	bool oldPause = AudioListener.pause;
	// 	try
	// 	{
	// 		target["kind"] = kind;
	// 		Task<JSONObject> prepare = UwpMonetization.Api("ad_prepare", target);
	// 		while (!prepare.IsCompleted) yield return null;
	// 		if (prepare.IsFaulted)
	// 		{
	// 			UwpMonetization.Report(prepare.Exception.GetBaseException());
	// 			yield break;
	// 		}
	// 		JSONObject intent = prepare.Result;
	// 		placement = intent["placement"].str;
	// 		bool ended = false;
	// 		bool completed = false;
	// 		errorMessage = null;
	// 		finished = (id, args) =>
	// 		{
	// 			if (id == placement)
	// 			{
	// 				completed = args.IsCompletedView;
	// 				ended = true;
	// 			}
	// 		};
	// 		Vungle.onAdFinishedEvent += finished;
	// 		AudioListener.pause = true;
	// 		Vungle.playAd(new Dictionary<string, object> { { "userTag", intent["ad_intent"].str } }, placement);
	// 		float deadline = Time.realtimeSinceStartup + 180f;
	// 		while (!ended && errorMessage == null && Time.realtimeSinceStartup < deadline) yield return null;
	// 		AudioListener.pause = oldPause;
	// 		if (!ended || !completed)
	// 		{
	// 			SystemMsg.show_msg("Video was not completed. No client-side reward was granted.", MsgTy.kOK);
	// 			yield break;
	// 		}
	// 		deadline = Time.realtimeSinceStartup + 30f;
	// 		do
	// 		{
	// 			Task<JSONObject> claim = UwpMonetization.Api("ad_claim",
	// 				new Dictionary<string, object> { { "ad_intent", intent["ad_intent"].str } });
	// 			while (!claim.IsCompleted) yield return null;
	// 			if (claim.IsFaulted)
	// 			{
	// 				UwpMonetization.Report(claim.Exception.GetBaseException());
	// 				yield break;
	// 			}
	// 			if (claim.Result["status"].str == "granted")
	// 			{
	// 				NetDataMgr.Instance.MyUserInfo_.gold_ = long.Parse(claim.Result["curGold"].str);
	// 				NetDataMgr.Instance.MyUserInfo_.jewel_ = long.Parse(claim.Result["curJewel"].str);
	// 				onReward(claim.Result);
	// 				yield break;
	// 			}
	// 			yield return new WaitForSecondsRealtime(2f);
	// 		} while (Time.realtimeSinceStartup < deadline);
	// 		SystemMsg.show_msg("Waiting for Vungle server verification. Your balance/timer will update after confirmation; reopen the lobby.", MsgTy.kOK);
	// 	}
	// 	finally
	// 	{
	// 		AudioListener.pause = oldPause;
	// 		if (finished != null) Vungle.onAdFinishedEvent -= finished;
	// 		finished = null;
	// 		busy = false;
	// 		if (placement != null) Vungle.loadAd(placement);
	// 		onFinished?.Invoke();
	// 	}
	// }
}
