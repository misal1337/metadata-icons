// Metadata icons: makes icons the Devices and Printers Metadata Authoring Wizard accepts, and installs a
// fix that makes the wizard's "Create metadata package" work again on current Windows.
//
// Command line:
//   Metadata.icons.exe                         the window
//   Metadata.icons.exe picture.png             the window, with the picture loaded
//   Metadata.icons.exe --fix                   the window, on the Wizard fix page
//   Metadata.icons.exe --png-maker [picture]   the window, on the .png maker page (with the picture loaded)
//   Metadata.icons.exe --icon in.png out.ico   make an icon without the window (exit 0 = the wizard accepts it)
//   Metadata.icons.exe --png in.jpg out.png [--inside] [--no-trim] [--keep-background] [--square] [--centre] [--space N]
//                                              [--keep-size] [--upscale]
//                                              a PNG with the background removed, without the window
//                                              (--upscale: AI 2× first, for pictures up to 2048 px)
//   Metadata.icons.exe --install | --uninstall the wizard fix (asks for admin rights)
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Windows;

internal static class Program
{
	public static bool IsAdmin() => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

	/// <summary>Runs --install or --uninstall in an elevated copy of this exe and returns its message.</summary>
	public static int RunElevated(string action, out string message)
	{
		string result = Path.Combine(Path.GetTempPath(), "Metadata.icons-" + Guid.NewGuid().ToString("N") + ".txt");
		var psi = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--" + action + " --result \"" + result + "\"")
		{
			UseShellExecute = true,
			Verb = "runas",
			WindowStyle = ProcessWindowStyle.Hidden,
		};
		try
		{
			using (Process p = Process.Start(psi))
			{
				p.WaitForExit();
				message = File.Exists(result) ? File.ReadAllText(result) : "Something went wrong (exit code " + p.ExitCode + ").";
				try { File.Delete(result); } catch (Exception) { }
				return p.ExitCode;
			}
		}
		catch (Win32Exception ex)
		{
			message = ex.NativeErrorCode == 1223 ? "Cancelled. Nothing was changed." : ex.Message;
			return ex.NativeErrorCode == 1223 ? 1223 : 1;
		}
	}

	public static int Do(string action, out string message)
	{
		int code;
		try
		{
			message = action == "install" ? Fix.Install(out code) : Fix.Uninstall(out code);
		}
		catch (Exception ex)
		{
			message = ex.Message;
			return 1;
		}
		return code;
	}

	[STAThread]
	private static int Main(string[] args)
	{
		string action = null, resultFile = null, picture = null;
		bool updated = false, fixPage = false, pngPage = false;
		for (int i = 0; i < args.Length; i++)
		{
			switch (args[i].ToLowerInvariant())
			{
				case "--install":
				case "/install":
					action = "install";
					break;
				case "--uninstall":
				case "/uninstall":
					action = "uninstall";
					break;
				case "--result":
					if (i + 1 < args.Length) resultFile = args[++i];
					break;
				case "--updated":
					updated = true;
					break;
				case "--fix":
					fixPage = true;
					break;
				case "--png-maker":
					pngPage = true;
					break;
				case "--icon":
					if (i + 2 >= args.Length) return 2;
					try
					{
						IconResult r = IconBuilder.Build(IconBuilder.Load(args[i + 1]));
						IconBuilder.Save(r, args[i + 2]);
						string check = IconBuilder.CheckWithWizard(args[i + 2]);
						return check == null || check == "" ? 0 : 1;
					}
					catch (Exception)
					{
						return 1;
					}
				case "--png":
					if (i + 2 >= args.Length) return 2;
					try
					{
						var o = new PngMaker.Options();
						bool upscale = false;
						for (int j = i + 3; j < args.Length; j++)
						{
							string f = args[j].ToLowerInvariant();
							if (f == "--keep-background") o.Remove = false;
							else if (f == "--inside") o.Inside = true;
							else if (f == "--no-trim") o.Trim = false;
							else if (f == "--square") o.Square = true;
							else if (f == "--centre" || f == "--center") o.Centre = true;
							else if (f == "--space" && j + 1 < args.Length && int.TryParse(args[j + 1], out int sp)) { o.Space = Math.Max(0, Math.Min(1000, sp)); j++; }
							else if (f == "--keep-size") o.Keep = true;
							else if (f == "--upscale") upscale = true;
						}
						Img src = PngMaker.LoadLargest(args[i + 1]);
						if (upscale && Math.Max(src.W, src.H) <= Upscaler.MaxSide) src = Upscaler.Up2(src, null, System.Threading.CancellationToken.None);
						PngMaker.Save(PngMaker.Make(src, o).Image, args[i + 2]);
						return 0;
					}
					catch (Exception)
					{
						return 1;
					}
				default:
					if (!args[i].StartsWith("-") && File.Exists(args[i])) picture = args[i];
					break;
			}
		}
		if (action != null)
		{
			int code = IsAdmin() ? Do(action, out string message) : RunElevated(action, out message);
			if (resultFile != null)
			{
				try { File.WriteAllText(resultFile, message); } catch (Exception) { }
			}
			return code;
		}
		if (updated) Update.CleanUp();
		var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
		return app.Run(new MainWindow(picture, updated, fixPage, pngPage));
	}
}
