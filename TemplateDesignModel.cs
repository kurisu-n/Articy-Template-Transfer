using System.Collections.Generic;

namespace Kurisu.TemplateTransfer
{
	// The JSON shape written by "Export Template Design" and read by the import.
	// Everything is keyed by technical name, never by object id, because ids differ between projects.
	// Multi-language texts are stored per culture name (for example "el-GR"), not per language id,
	// for the same reason.

	/// <summary>Root of a Template Design transfer file.</summary>
	public class TemplateDesignFile
	{
		public string Format { get; set; } = "Kurisu.TemplateTransfer";
		public int FormatVersion { get; set; } = 1;
		public string PluginVersion { get; set; }
		public string SourceProjectFolder { get; set; }
		public string ExportedAtUtc { get; set; }

		public List<LanguageDto> Languages { get; set; } = new List<LanguageDto>();
		public List<PropertyDefinitionDto> PropertyDefinitions { get; set; } = new List<PropertyDefinitionDto>();
		public List<FeatureDto> Features { get; set; } = new List<FeatureDto>();
		public List<TemplateDto> Templates { get; set; } = new List<TemplateDto>();
		public List<VariableSetDto> VariableSets { get; set; } = new List<VariableSetDto>();

		/// <summary>
		/// Localization and voice-over flags of articy's built-in text properties, per object type.
		/// Feature properties carry their own flags (IsMultiLanguage, HasVoiceOver) in Features.
		/// </summary>
		public List<LocalizationSettingDto> LocalizationSettings { get; set; } = new List<LocalizationSettingDto>();

		/// <summary>Every object that could not be read, with the reason, so a partial export is visible as partial.</summary>
		public List<string> Errors { get; set; } = new List<string>();
	}

	/// <summary>Whether one built-in property of one object type is localized and has voice-over.</summary>
	public class LocalizationSettingDto
	{
		public string ObjectType { get; set; }
		public string Property { get; set; }
		public bool Localized { get; set; }
		public bool VoiceOver { get; set; }
	}

	public class LanguageDto
	{
		public string CultureName { get; set; }
		public string DisplayName { get; set; }
		public bool IsPrimary { get; set; }
		public bool IsVoiceOver { get; set; }
	}

	/// <summary>A reusable property definition from the Template Design's property templates folder.</summary>
	public class PropertyDefinitionDto
	{
		public string TechnicalName { get; set; }
		public string DisplayName { get; set; }
		public string ObjectType { get; set; }
		public List<string> FolderPath { get; set; }
		public PropertyDto Property { get; set; }
	}

	public class FeatureDto
	{
		public string TechnicalName { get; set; }
		public Dictionary<string, string> DisplayName { get; set; }
		public List<string> FolderPath { get; set; }
		public List<PropertyDto> Properties { get; set; } = new List<PropertyDto>();
	}

	public class TemplateDto
	{
		public string TechnicalName { get; set; }
		public Dictionary<string, string> DisplayName { get; set; }
		public string ModelType { get; set; }
		public List<string> FolderPath { get; set; }
		public string Color { get; set; }
		public string IconPngBase64 { get; set; }
		public List<FeatureUsageDto> Features { get; set; } = new List<FeatureUsageDto>();
	}

	/// <summary>
	/// A feature as used by one template. Its properties carry the template-level values, which can
	/// differ from the feature's own defaults.
	/// </summary>
	public class FeatureUsageDto
	{
		public string TechnicalName { get; set; }
		public int SortOrder { get; set; }
		public List<PropertyDto> Properties { get; set; } = new List<PropertyDto>();
	}

	/// <summary>
	/// One property. Kind names the blueprint class; only the fields that kind uses are filled.
	/// </summary>
	public class PropertyDto
	{
		public string Kind { get; set; }
		public string TechnicalName { get; set; }
		public Dictionary<string, string> DisplayName { get; set; }
		public string FromDefinition { get; set; }

		public string Tooltip { get; set; }
		public bool? IsMandatory { get; set; }
		public bool? IsReadOnly { get; set; }
		public bool? AddToXmlExport { get; set; }
		public bool? ShowInFlow { get; set; }
		public int GridX { get; set; }
		public int GridY { get; set; }
		public int Width { get; set; }
		public int Height { get; set; }

		// Text
		public string Size { get; set; }
		public Dictionary<string, string> DefaultText { get; set; }
		public string Placeholder { get; set; }
		public string InvalidCharacters { get; set; }
		public int? MaxLength { get; set; }
		public bool? IsMultiLanguage { get; set; }
		public bool? HasVoiceOver { get; set; }

		// Number
		public double? DefaultNumber { get; set; }
		public double? MinimumValue { get; set; }
		public double? MaximumValue { get; set; }
		public int? Precision { get; set; }
		public string Unit { get; set; }
		public bool? UseDigitGrouping { get; set; }

		// Boolean
		public bool? DefaultBoolean { get; set; }
		public bool? DisplayAsDropDownList { get; set; }

		// DropDown
		public int? DefaultEntryValue { get; set; }
		public bool? SortByDisplayName { get; set; }
		public List<DropDownEntryDto> Entries { get; set; }

		// Script
		public string DefaultScript { get; set; }
		public string ExpressionType { get; set; }

		// Slot and Strip
		public string SupportedAssetTypes { get; set; }
		public List<AllowedObjectTypeDto> AllowedObjectTypes { get; set; }
		public int? MaxAmountOfReferences { get; set; }

		/// <summary>
		/// Objects used as default values of a slot or strip. They cannot be carried to another
		/// project, so they are recorded for the report and cleared on import.
		/// </summary>
		public List<string> DefaultObjectReferences { get; set; }

		// QueryStrip
		public string Query { get; set; }
	}

	public class DropDownEntryDto
	{
		public string TechnicalName { get; set; }
		public Dictionary<string, string> DisplayName { get; set; }
		public int? Value { get; set; }
		public int? SortIndex { get; set; }
	}

	public class AllowedObjectTypeDto
	{
		public string ObjectType { get; set; }
		public bool? WithoutTemplate { get; set; }
		public bool? WithAnyTemplate { get; set; }
		public bool? WithSpecificTemplates { get; set; }

		/// <summary>Allowed templates by technical name, remapped to ids in the target on import.</summary>
		public List<string> SpecificTemplates { get; set; }
	}

	/// <summary>
	/// A global variable set. Variables are kept as their raw articy properties for now, because their
	/// property names have not been confirmed against a live project yet.
	/// </summary>
	public class VariableSetDto
	{
		public string TechnicalName { get; set; }
		public Dictionary<string, string> RawProperties { get; set; }
		public List<Dictionary<string, string>> Variables { get; set; } = new List<Dictionary<string, string>>();
	}
}
