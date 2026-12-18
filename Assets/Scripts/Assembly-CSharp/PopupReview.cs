using UnityEngine;

public class PopupReview : MonoBehaviour
{
	private const string Matches = "Review.CompletedMatches";
	internal static bool Pending { get; private set; }

	private static string StoreUrl()
	{
#if UNITY_IOS
		return null;
#elif UNITY_EDITOR
		return "Editor preview";
#elif UNITY_ANDROID && AMAZON_STORE
		// return "https://www.amazon.com/gp/mas/dl/android?p=" + Application.identifier;
		return "amzn://apps/android?asin=B0HRTB53SN";
#elif UNITY_ANDROID && GOOGLE_PLAY
		return "https://play.google.com/store/apps/details?id=" + Application.identifier;
#elif UNITY_WSA && ENABLE_WINMD_SUPPORT
		return "ms-windows-store://review/?PFN=" + Windows.ApplicationModel.Package.Current.Id.FamilyName;
#else
		return null;
#endif
	}

	internal static void RecordMatch(bool won)
	{
		int interval = JsonTableMgr.inst_.config_.review_match_interval_;
		Pending = false;
		if (interval <= 0 || GamePrefs.GetInt(SaveStr.REVIEW) != 0 || StoreUrl() == null) return;
		int count = GamePrefs.GetInt(Matches);
		if (count < interval)
		{
			GamePrefs.SetInt(Matches, ++count);
			GamePrefs.Save();
		}
		Pending = won && count >= interval;
	}

	internal void ShowIfPending()
	{
		if (!Pending) return;
		Pending = false;
		transform.SetAsLastSibling();
		gameObject.SetActive(true);
	}

	private void Dismiss(bool later)
	{
		if (later) GamePrefs.SetInt(Matches, 0);
		else GamePrefs.SetInt(SaveStr.REVIEW, 1);
		GamePrefs.Save();
		gameObject.SetActive(false);
	}

	public void on_btn_no_click()
	{
		Dismiss(false);
	}

	public void on_btn_yes_click()
	{
		string url = StoreUrl();
		if (url == null)
		{
			Debug.LogWarning("No review destination configured for this platform.");
			Dismiss(true);
			return;
		}
		Dismiss(false);
#if UNITY_EDITOR
		Debug.Log("Review preview: Store navigation is disabled in the Editor.");
#elif UNITY_WSA && ENABLE_WINMD_SUPPORT
		UnityEngine.WSA.Launcher.LaunchUri(url, false);
#else
		Application.OpenURL(url);
#endif
	}

	public void on_btn_later_click()
	{
		Dismiss(true);
	}
}
