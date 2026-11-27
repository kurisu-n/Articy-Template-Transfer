using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using Articy.Api;
using Articy.Api.Plugins;

namespace Kurisu.TemplateTransfer
{
	public partial class Plugin
	{
		/// <summary>
		/// Writes every object under Template Design and Global Variables to a text file, with all of
		/// its raw articy properties. Reads through ObjectProxy only and never opens a blueprint, so it
		/// cannot change the project. It is the reference the blueprint export is checked against, and
		/// the fallback read path if blueprints turn out to leave the project marked as changed.
		/// </summary>
		private void DumpTemplateDesign(MacroCommandDescriptor aDescriptor, List<ObjectProxy> aSelectedObjects)
		{
			RunGuarded("Dump Template Design", DumpTemplateDesignBody);
		}

		private void DumpTemplateDesignBody()
		{
			var path = AskSavePath("Dump Template Design", "TemplateDesign_Dump.txt", "Text file (*.txt)|*.txt");
			if (path == null)
				return;

			var sb = new StringBuilder();
			sb.AppendLine("Template Design dump, " + DateTime.UtcNow.ToString("u"));
			sb.AppendLine("Project folder: " + Session.GetProjectFolderPath());
			sb.AppendLine();

			int count = 0;
			foreach (var root in new[] { SystemFolderNames.TemplateDesign, SystemFolderNames.GlobalVariables })
			{
				var folder = Session.GetSystemFolder(root);
				if (folder == null)
				{
					sb.AppendLine("!! System folder not found: " + root);
					continue;
				}
				count += DumpRecursive(folder, 0, sb);
			}

			File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
			Session.ShowMessageBox(
				$"Wrote {count} objects to\n{path}\n\nThis command only reads, so the project should not be marked as changed.",
				"Dump Template Design", MessageBoxButton.OK, MessageBoxImage.Information);
		}

		private int DumpRecursive(ObjectProxy aObject, int aDepth, StringBuilder aOut)
		{
			var indent = new string(' ', aDepth * 2);
			aOut.AppendLine($"{indent}[{aObject.ObjectType}] {SafeTechnicalName(aObject)} \"{SafeDisplayName(aObject)}\" id=0x{aObject.Id:X16}");

			List<string> names;
			try
			{
				names = aObject.GetAvailableProperties();
			}
			catch (Exception ex)
			{
				aOut.AppendLine($"{indent}    !! GetAvailableProperties failed: {ex.Message}");
				names = new List<string>();
			}

			foreach (var name in names)
				aOut.AppendLine($"{indent}    {name} = {FormatRawValue(aObject, name)}");

			int count = 1;
			foreach (var child in ChildrenOf(aObject))
				count += DumpRecursive(child, aDepth + 1, aOut);

			return count;
		}

		/// <summary>
		/// Children of an object, never null. articy returns null rather than an empty list for objects
		/// that cannot have children, which crashed 0.1.0.
		/// </summary>
		private static IList<ObjectProxy> ChildrenOf(ObjectProxy aObject)
		{
			try
			{
				if (!aObject.CanHaveChildren)
					return new List<ObjectProxy>();
				return aObject.GetSortedChildren() ?? aObject.GetChildren() ?? new List<ObjectProxy>();
			}
			catch
			{
				return new List<ObjectProxy>();
			}
		}

		/// <summary>
		/// Runs a command body and reports any exception in a message box. articy treats an exception
		/// escaping a plugin command as fatal and closes the whole application, so no command may let one out.
		/// </summary>
		private void RunGuarded(string aCaption, Action aBody)
		{
			try
			{
				aBody();
			}
			catch (Exception ex)
			{
				Session.ShowMessageBox($"{aCaption} failed:\n\n{ex}", aCaption, MessageBoxButton.OK, MessageBoxImage.Error);
			}
		}

		/// <summary>Reads one raw property as text, without letting a failing property stop the dump.</summary>
		private static string FormatRawValue(ObjectProxy aObject, string aName)
		{
			try
			{
				var value = aObject[aName];
				switch (value)
				{
					case null:
						return "(null)";
					case ObjectProxy proxy:
						return $"-> [{proxy.ObjectType}] {SafeTechnicalName(proxy)} id=0x{proxy.Id:X16}";
					case string s:
						return "\"" + s.Replace("\r", "\\r").Replace("\n", "\\n") + "\"";
					case System.Collections.IEnumerable list:
						var parts = new List<string>();
						foreach (var item in list)
							parts.Add(item is ObjectProxy p ? $"{SafeTechnicalName(p)}(0x{p.Id:X})" : item?.ToString() ?? "(null)");
						return "[" + string.Join(", ", parts) + "]";
					default:
						return value.ToString();
				}
			}
			catch (Exception ex)
			{
				return "!! " + ex.GetType().Name + ": " + ex.Message;
			}
		}
	}
}
