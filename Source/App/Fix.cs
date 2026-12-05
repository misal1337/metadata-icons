using System;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

internal static class Fix
{
	public class State
	{
		public string WizardDir;

		public bool CommandIsOurs;

		public bool LauncherPresent;

		public bool ProviderPresent;

		public bool Installed
		{
			get
			{
				if (CommandIsOurs)
				{
					return LauncherPresent;
				}
				return false;
			}
		}

		public bool Partly => CommandIsOurs != LauncherPresent;
	}

	private const string ProviderKey = "SOFTWARE\\Microsoft\\Function Discovery\\Categories\\Provider\\Microsoft.Base.DeviceDisplayObjects";

	public const string LauncherName = "DeviceMetadataWizardFix.exe";

	private static bool IsOurs(string exe)
	{
		if (exe != null)
		{
			return Path.GetFileName(exe).Equals("DeviceMetadataWizardFix.exe", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static State Read()
	{
		State state = new State();
		state.WizardDir = Wizard.FindDir();
		state.CommandIsOurs = IsOurs(Wizard.ExeFromCommand(Wizard.ReadCommand()));
		state.LauncherPresent = state.WizardDir != null && File.Exists(Path.Combine(state.WizardDir, "DeviceMetadataWizardFix.exe"));
		using RegistryKey registryKey = Wizard.Hklm().OpenSubKey("SOFTWARE\\Microsoft\\Function Discovery\\Categories\\Provider\\Microsoft.Base.DeviceDisplayObjects");
		state.ProviderPresent = registryKey != null;
		return state;
	}

	public static string Install(out int code)
	{
		string text = Wizard.FindDir();
		if (text == null)
		{
			code = 2;
			return "The Metadata Authoring Wizard isn't installed. Install it first, then run this again.";
		}
		string text2 = Path.Combine(text, "DeviceMetadataWizardFix.exe");
		try
		{
			using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("launcher.exe");
			using FileStream destination = new FileStream(text2, FileMode.Create, FileAccess.Write, FileShare.None);
			stream.CopyTo(destination);
		}
		catch (IOException)
		{
			code = 1;
			return "Couldn't replace DeviceMetadataWizardFix.exe. Close the Metadata Wizard and try again.";
		}
		catch (UnauthorizedAccessException)
		{
			code = 1;
			return "Windows refused to write to the wizard's folder.";
		}
		using (RegistryKey registryKey = Wizard.Hklm().CreateSubKey("SOFTWARE\\Classes\\DeviceDisplayObject\\AllItems\\Shell\\Microsoft.DeviceMetadataWizard"))
		{
			if (registryKey.GetValue("MuiVerb") == null)
			{
				registryKey.SetValue("MuiVerb", "Create metadata package");
			}
			if (registryKey.GetValue("Icon") == null)
			{
				registryKey.SetValue("Icon", Path.Combine(text, "DeviceMetadataWizard.exe"));
			}
			using RegistryKey registryKey2 = registryKey.CreateSubKey("Command");
			string text3 = registryKey2.GetValue("") as string;
			if (!IsOurs(Wizard.ExeFromCommand(text3)) && !string.IsNullOrEmpty(text3) && registryKey.GetValue("MetadataWizardFixOriginalCommand") == null)
			{
				registryKey.SetValue("MetadataWizardFixOriginalCommand", text3);
			}
			// The switch first: the wizard reads the first argument, and with "%1" there it would ask a
			// Windows component that Windows 11 no longer has.
			registryKey2.SetValue("", "\"" + text2 + "\" /device \"%1\"");
		}
		code = 0;
		return "Fix installed. Right-click a device in Devices and Printers and choose Create metadata package.";
	}

	public static string Uninstall(out int code)
	{
		string text = Wizard.FindDir();
		string text2 = Wizard.ExeFromCommand(Wizard.ReadCommand());
		if (text == null && text2 != null)
		{
			try
			{
				text = Path.GetDirectoryName(text2);
			}
			catch (Exception)
			{
			}
		}
		if (text != null)
		{
			string path = Path.Combine(text, "DeviceMetadataWizardFix.exe");
			try
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
			}
			catch (IOException)
			{
				code = 1;
				return "Couldn't remove DeviceMetadataWizardFix.exe. Close the Metadata Wizard and try again.";
			}
			catch (UnauthorizedAccessException)
			{
				code = 1;
				return "Windows refused to change the wizard's folder.";
			}
		}
		using (RegistryKey registryKey = Wizard.Hklm().OpenSubKey("SOFTWARE\\Classes\\DeviceDisplayObject\\AllItems\\Shell\\Microsoft.DeviceMetadataWizard", writable: true))
		{
			if (registryKey != null)
			{
				string value = registryKey.GetValue("MetadataWizardFixOriginalCommand") as string;
				if (IsOurs(text2))
				{
					if (string.IsNullOrEmpty(value) && text != null)
					{
						value = Path.Combine(text, "DeviceMetadataWizard.exe") + " %1";
					}
					using RegistryKey registryKey2 = registryKey.CreateSubKey("Command");
					if (!string.IsNullOrEmpty(value))
					{
						registryKey2.SetValue("", value);
					}
				}
				if (registryKey.GetValue("MetadataWizardFixOriginalCommand") != null)
				{
					registryKey.DeleteValue("MetadataWizardFixOriginalCommand", throwOnMissingValue: false);
				}
			}
		}
		code = 0;
		return "Fix removed. The menu item runs the original wizard again.";
	}
}
