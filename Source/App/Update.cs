// Updates from GitHub. The app checks once, a few seconds after it starts, and says nothing unless a
// newer release is out: then the update button shows a dot. Clicking it downloads the new exe, checks it
// against the SHA-256 digest GitHub lists for it, swaps it in for this one and starts it.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;

internal static class Update
{
	public const string Repo = "misal1337/metadata-icons";
	public const string AssetName = "Metadata.icons.exe";

	public class Release
	{
		public string Tag, Page, Url, Digest;
	}

	public static string Version
	{
		get
		{
			Version v = Assembly.GetExecutingAssembly().GetName().Version;
			return v.Major + "." + v.Minor;
		}
	}

	private static HttpWebRequest Request(string url, string accept)
	{
		ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
		var req = (HttpWebRequest)WebRequest.Create(url);
		req.UserAgent = "Metadata.icons/" + Version;
		req.Accept = accept;
		req.Timeout = 60000;
		req.ReadWriteTimeout = 60000;
		return req;
	}

	/// <summary>The newest release on GitHub. Throws when GitHub can't be reached.</summary>
	public static Release Latest()
	{
		string json;
		using (var resp = (HttpWebResponse)Request("https://api.github.com/repos/" + Repo + "/releases/latest", "application/vnd.github+json").GetResponse())
		using (var r = new StreamReader(resp.GetResponseStream()))
			json = r.ReadToEnd();
		var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
		var rel = new Release { Tag = ((d["tag_name"] as string) ?? "").TrimStart('v'), Page = d["html_url"] as string };
		if (d.TryGetValue("assets", out object assets) && assets is IEnumerable list)
		{
			foreach (object o in list)
			{
				if (o is Dictionary<string, object> a && string.Equals(a["name"] as string, AssetName, StringComparison.OrdinalIgnoreCase))
				{
					rel.Url = a["url"] as string;
					rel.Digest = a.TryGetValue("digest", out object dg) ? ((dg as string) ?? "").Replace("sha256:", "") : "";
				}
			}
		}
		return rel;
	}

	/// <summary>Whether version a is above b ("1.10" is above "1.9").</summary>
	public static bool Newer(string a, string b)
	{
		string[] pa = a.Split('.'), pb = b.Split('.');
		for (int i = 0; i < Math.Max(pa.Length, pb.Length); i++)
		{
			int x = 0, y = 0;
			if (i < pa.Length) int.TryParse(pa[i], out x);
			if (i < pb.Length) int.TryParse(pb[i], out y);
			if (x != y) return x > y;
		}
		return false;
	}

	/// <summary>Downloads the release's exe, checks it, puts it in place of this one and starts it.
	/// Returns null when the new copy is starting (this one should close), or what went wrong.</summary>
	public static string Install(Release rel)
	{
		string exe = Assembly.GetExecutingAssembly().Location;
		string tmp = exe + ".new", old = exe + ".old";
		try
		{
			// The API's asset address, not the browser one: after a release is replaced, the browser address
			// can serve the old file for a while.
			using (var resp = (HttpWebResponse)Request(rel.Url, "application/octet-stream").GetResponse())
			using (Stream src = resp.GetResponseStream())
			using (var dst = new FileStream(tmp, FileMode.Create, FileAccess.Write))
				src.CopyTo(dst);
		}
		catch (UnauthorizedAccessException)
		{
			return "folder";
		}
		catch (Exception ex)
		{
			TryDelete(tmp);
			return "the download failed (" + ex.Message + ")";
		}
		string hash;
		using (var sha = SHA256.Create())
		using (var f = File.OpenRead(tmp))
			hash = BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "");
		if (string.IsNullOrEmpty(rel.Digest) || !hash.Equals(rel.Digest, StringComparison.OrdinalIgnoreCase))
		{
			TryDelete(tmp);
			return "the downloaded file doesn't match the release's SHA-256";
		}
		try
		{
			TryDelete(old);
			File.Move(exe, old);
		}
		catch (Exception ex)
		{
			TryDelete(tmp);
			return "can't replace the app (" + ex.Message + ")";
		}
		try
		{
			File.Move(tmp, exe);
			Process.Start(new ProcessStartInfo(exe, "--updated") { UseShellExecute = false });
		}
		catch (Exception ex)
		{
			TryDelete(exe);
			try { File.Move(old, exe); } catch (Exception) { }
			return "the new version didn't start (" + ex.Message + ")";
		}
		return null;
	}

	/// <summary>In the copy an update started: removes the old exe once the old copy has closed.</summary>
	public static void CleanUp()
	{
		string old = Assembly.GetExecutingAssembly().Location + ".old";
		new Thread(() =>
		{
			for (int i = 0; i < 50 && File.Exists(old); i++)
			{
				TryDelete(old);
				Thread.Sleep(200);
			}
		}) { IsBackground = true }.Start();
	}

	private static void TryDelete(string path)
	{
		try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { }
	}
}
