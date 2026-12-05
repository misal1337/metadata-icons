using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using DeviceMetadataWizard;

// DeviceMetadataWizardFix.exe opens Microsoft's Device Metadata Authoring Wizard with a device's details
// filled in. The wizard got them from a Windows component that Windows 11 no longer has; this reads them
// with DevQuery (DevQuery.cs) and puts them in the wizard's window through the wizard's own public API.
// It lives next to DeviceMetadataWizard.exe and is built against it (build.ps1).
//
// Explorer's "Create metadata package" runs it as: DeviceMetadataWizardFix.exe /device "<device path>".
// The switch comes first so the wizard, which looks at the first argument, doesn't try the missing
// component itself. /selftest {container} fills the window, writes what it shows to
// %TEMP%\DeviceMetadataWizardFix-selftest.txt and closes.
internal static class Program
{
	[STAThread]
	private static int Main(string[] args)
	{
		bool selftest = args.Length >= 2 && args[0].Equals("/selftest", StringComparison.OrdinalIgnoreCase);
		string container = args.Length >= 2 ? ExtractGuid(string.Join(" ", args, 1, args.Length - 1)) : null;

		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(false);
		MainForm form = new MainForm();
		if (container != null)
		{
			Dictionary<string, object> props = DevQuery.ContainerProperties(container);
			form.Load += (s, e) => Fill(form, props); // after the wizard's own Load, which builds its pages
		}
		if (selftest)
		{
			form.Load += (s, e) => Report(form);
			form.Shown += (s, e) => form.Close();
			form.Opacity = 0.0;
		}
		Application.Run(form);
		return 0;
	}

	// ExtractGuid finds the device's container ID: the last GUID in the argument (Explorer's path ends
	// with it, URL-encoded).
	private static string ExtractGuid(string s)
	{
		s = Uri.UnescapeDataString(s.Replace("+", "%2B"));
		MatchCollection m = Regex.Matches(s, "[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}");
		return m.Count == 0 ? null : "{" + m[m.Count - 1].Value.ToUpperInvariant() + "}";
	}

	// The properties, as "fmtid,pid" in DevQuery's dictionary.
	private const string Manufacturer = "656a3bb3-ecc0-43fd-8477-4ae0404a96cd,8192";
	private const string ModelName = "656a3bb3-ecc0-43fd-8477-4ae0404a96cd,8194";
	private const string ModelNumber = "656a3bb3-ecc0-43fd-8477-4ae0404a96cd,8195";
	private const string Description1 = "78c34fc8-104a-4aca-9ea4-524d52996e57,81";
	private const string Description2 = "78c34fc8-104a-4aca-9ea4-524d52996e57,82";
	private const string Associations = "78c34fc8-104a-4aca-9ea4-524d52996e57,80";
	private const string ModelId = "80d81ea6-7473-4b0c-8216-efc11a2c4c8b,2";
	private const string PrimaryCategory = "78c34fc8-104a-4aca-9ea4-524d52996e57,97";

	private static void SetText(TextBox box, Dictionary<string, object> p, string key)
	{
		if (p.TryGetValue(key, out object v) && v is string s)
		{
			box.Text = s;
		}
	}

	// Fill does what the wizard did with the old component's answers.
	private static void Fill(MainForm form, Dictionary<string, object> p)
	{
		SetText(form.Manufacturer, p, Manufacturer);
		SetText(form.ModelName, p, ModelName);
		SetText(form.ModelNumber, p, ModelNumber);
		SetText(form.Description1, p, Description1);
		SetText(form.Description2, p, Description2);
		if (p.TryGetValue(Associations, out object v) && v is string[] assoc)
		{
			foreach (string a in assoc)
			{
				int i = a.IndexOf("HardwareId", StringComparison.Ordinal);
				if (i < 0)
				{
					continue;
				}
				string id = a.Substring(i + "HardwareId".Length + 1).Replace('#', '\\');
				if (!form.HardwareId.Items.Contains(id))
				{
					form.HardwareId.Items.Add(id);
				}
			}
		}
		if (p.TryGetValue(ModelId, out v) && v is Guid g && !form.ModelId.Items.Contains(g.ToString()))
		{
			form.ModelId.Items.Add(g.ToString());
		}
		if (p.TryGetValue(PrimaryCategory, out v) && v is string category)
		{
			SetCategory(form, category);
		}
	}

	// SetCategory ticks the category in the tree (the wizard then lists it under Primary category), picks
	// it there and opens the tree down to it.
	private static void SetCategory(MainForm form, string category)
	{
		TreeNode node = FindNode(form.AvailableCategories.Nodes, category);
		if (node == null)
		{
			return;
		}
		node.Checked = true;
		form.PrimaryCategory.Enabled = true;
		int i = form.PrimaryCategory.Items.IndexOf(category);
		form.PrimaryCategory.SelectedIndex = i >= 0 ? i : 0;
		for (TreeNode n = node.Parent; n != null; n = n.Parent)
		{
			n.Expand();
		}
	}

	private static TreeNode FindNode(TreeNodeCollection nodes, string tag)
	{
		foreach (TreeNode n in nodes)
		{
			if (n.Tag != null && string.Equals(n.Tag.ToString(), tag, StringComparison.Ordinal))
			{
				return n;
			}
			TreeNode found = FindNode(n.Nodes, tag);
			if (found != null)
			{
				return found;
			}
		}
		return null;
	}

	private static void Report(MainForm form)
	{
		StringBuilder sb = new StringBuilder();
		sb.AppendLine("Manufacturer = " + form.Manufacturer.Text);
		sb.AppendLine("ModelName = " + form.ModelName.Text);
		sb.AppendLine("ModelNumber = " + form.ModelNumber.Text);
		sb.AppendLine("Description1 = " + form.Description1.Text);
		sb.AppendLine("Description2 = " + form.Description2.Text);
		sb.AppendLine("HardwareId:");
		foreach (object item in form.HardwareId.Items)
		{
			sb.AppendLine("    " + item);
		}
		sb.AppendLine("ModelId:");
		foreach (object item in form.ModelId.Items)
		{
			sb.AppendLine("    " + item);
		}
		sb.AppendLine("Primary category list: " + form.PrimaryCategory.Items.Count + " item(s), selected = " + form.PrimaryCategory.SelectedItem);
		File.WriteAllText(Path.Combine(Path.GetTempPath(), "DeviceMetadataWizardFix-selftest.txt"), sb.ToString());
	}
}
