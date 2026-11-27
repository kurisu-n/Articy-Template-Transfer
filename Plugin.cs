using System.Collections.Generic;
using Articy.Api;
using Articy.Api.Plugins;
using Texts = LIds.Kurisu.TemplateTransfer;

namespace Kurisu.TemplateTransfer
{
	/// <summary>
	/// Entry point of the Template Design Transfer plugin. Registers the global ribbon commands;
	/// the commands themselves live in the other partial files.
	/// </summary>
	public partial class Plugin : MacroPlugin
	{
		// Articy uses a backslash as the submenu separator inside CaptionLid. It builds each plugin's
		// submenus separately and never merges them across plugins, so a shared "Firecrest Roost" root
		// would appear once per plugin. Instead each plugin's top line names the studio and the plugin,
		// which keeps our plugins sorted together and tells them apart (Chris, 2026-11-23).
		private const string MenuPrefix = "Firecrest Roost: Template Transfer\\";

		public override string DisplayName
		{
			get { return LocalizeStringNoFormat(Texts.Plugin.DisplayName); }
		}

		public override string ContextName
		{
			get { return LocalizeStringNoFormat(Texts.Plugin.ContextName); }
		}

		public override List<MacroCommandDescriptor> GetMenuEntries(List<ObjectProxy> aSelectedObjects, ContextMenuContext aContext)
		{
			var result = new List<MacroCommandDescriptor>();
			if (aContext != ContextMenuContext.Global)
				return result;

			result.Add(new MacroCommandDescriptor
			{
				CaptionLid = MenuPrefix + "Dump Template Design (read only)",
				ModifiesData = false,
				Execute = DumpTemplateDesign
			});

			result.Add(new MacroCommandDescriptor
			{
				CaptionLid = MenuPrefix + "Export Template Design...",
				ModifiesData = false,
				Execute = ExportTemplateDesign
			});

			result.Add(new MacroCommandDescriptor
			{
				CaptionLid = MenuPrefix + "Import Template Design...",
				ModifiesData = true,
				Execute = ImportTemplateDesign
			});

			result.Add(new MacroCommandDescriptor
			{
				CaptionLid = MenuPrefix + "Self-Test (read only)",
				ModifiesData = false,
				Execute = RunTemplateSelfTest
			});

			return result;
		}
	}
}
