using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;
using Articy.Api;
using Articy.Api.Plugins;
using Articy.Api.ObjectCustomization;
using Microsoft.Win32;

namespace Kurisu.TemplateTransfer
{
	public partial class Plugin
	{
		// Property definition object types, mapped to the blueprint class that reads them.
		private static readonly ObjectType[] sDefinitionTypes =
		{
			ObjectType.BooleanPropertyTemplate, ObjectType.NumberPropertyTemplate, ObjectType.EnumPropertyTemplate,
			ObjectType.SlotPropertyTemplate, ObjectType.StripPropertyTemplate, ObjectType.QueryStripPropertyTemplate,
			ObjectType.ShortScriptPropertyTemplate, ObjectType.MediumScriptPropertyTemplate, ObjectType.LargeScriptPropertyTemplate,
			ObjectType.ShortTextPropertyTemplate, ObjectType.MediumTextPropertyTemplate, ObjectType.LargeTextPropertyTemplate,
		};

		/// <summary>
		/// Reads features, property definitions and templates through modify blueprints and writes them
		/// to JSON. The blueprints are never passed to an End call, so nothing is applied. Whether an
		/// unapplied blueprint still leaves the project marked as changed is exactly what this build
		/// is meant to find out.
		/// </summary>
		private void ExportTemplateDesign(MacroCommandDescriptor aDescriptor, List<ObjectProxy> aSelectedObjects)
		{
			RunGuarded("Export Template Design", ExportTemplateDesignBody);
		}

		private void ExportTemplateDesignBody()
		{
			var projectFolder = Session.GetProjectFolderPath();
			var suggested = SanitizeFileName(new DirectoryInfo(projectFolder.TrimEnd('\\', '/')).Name) + "_TemplateDesign.json";
			var path = AskSavePath("Export Template Design", suggested, "Template Design (*.json)|*.json");
			if (path == null)
				return;

			var file = new TemplateDesignFile
			{
				PluginVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString(),
				SourceProjectFolder = projectFolder,
				ExportedAtUtc = DateTime.UtcNow.ToString("u"),
			};

			ReadLanguages(file);
			ReadPropertyDefinitions(file);
			ReadFeatures(file);
			ReadTemplates(file);
			ReadVariableSets(file);
			ReadLocalizationSettings(file);

			var options = new JsonSerializerOptions
			{
				WriteIndented = true,
				// Keep Greek and other non-ASCII text readable in the file.
				Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
				DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
			};
			File.WriteAllText(path, JsonSerializer.Serialize(file, options));

			var summary =
				$"Wrote {path}\n\n" +
				$"Languages: {file.Languages.Count}\n" +
				$"Property definitions: {file.PropertyDefinitions.Count}\n" +
				$"Features: {file.Features.Count}\n" +
				$"Templates: {file.Templates.Count}\n" +
				$"Variable sets: {file.VariableSets.Count}\n" +
				$"Localization settings: {file.LocalizationSettings.Count}\n" +
				$"Errors: {file.Errors.Count}" +
				(file.Errors.Count > 0 ? "\n\n" + string.Join("\n", file.Errors.Take(10)) : "");
			Session.ShowMessageBox(summary, "Export Template Design", MessageBoxButton.OK,
				file.Errors.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
		}

		#region Readers

		private void ReadLanguages(TemplateDesignFile aFile)
		{
			try
			{
				var voiceOver = new HashSet<string>((Session.GetVoiceOverLanguages() ?? new List<Articy.Api.Data.ApiLanguageInfo>()).Select(l => l.CultureName));
				foreach (var lang in Session.GetTextLanguages() ?? new List<Articy.Api.Data.ApiLanguageInfo>())
				{
					aFile.Languages.Add(new LanguageDto
					{
						CultureName = lang.CultureName,
						DisplayName = lang.DisplayName,
						IsPrimary = lang.IsPrimary,
						IsVoiceOver = lang.IsVoiceOver || voiceOver.Contains(lang.CultureName),
					});
				}
			}
			catch (Exception ex)
			{
				aFile.Errors.Add("Languages: " + ex.Message);
			}
		}

		private void ReadPropertyDefinitions(TemplateDesignFile aFile)
		{
			foreach (var type in sDefinitionTypes)
			{
				foreach (var def in ObjectsOfType(type))
				{
					try
					{
						var property = ReadDefinitionProperty(def);
						aFile.PropertyDefinitions.Add(new PropertyDefinitionDto
						{
							TechnicalName = def.GetTechnicalName(),
							DisplayName = def.GetDisplayName(),
							ObjectType = def.ObjectType.ToString(),
							FolderPath = FolderPathOf(def),
							Property = property,
						});
					}
					catch (Exception ex)
					{
						aFile.Errors.Add($"Property definition {SafeTechnicalName(def)}: {ex.GetType().Name}: {ex.Message}");
					}
				}
			}
		}

		private PropertyDto ReadDefinitionProperty(ObjectProxy aDefinition)
		{
			switch (aDefinition.ObjectType)
			{
				case ObjectType.BooleanPropertyTemplate: return ReadProperty(Session.BeginModifyPropertyDefinition<BooleanPropertyBlueprint>(aDefinition.Id).Property);
				case ObjectType.NumberPropertyTemplate: return ReadProperty(Session.BeginModifyPropertyDefinition<NumberPropertyBlueprint>(aDefinition.Id).Property);
				case ObjectType.EnumPropertyTemplate: return ReadProperty(Session.BeginModifyPropertyDefinition<DropDownPropertyBlueprint>(aDefinition.Id).Property);
				case ObjectType.SlotPropertyTemplate: return ReadProperty(Session.BeginModifyPropertyDefinition<SlotPropertyBlueprint>(aDefinition.Id).Property);
				case ObjectType.StripPropertyTemplate: return ReadProperty(Session.BeginModifyPropertyDefinition<StripPropertyBlueprint>(aDefinition.Id).Property);
				case ObjectType.QueryStripPropertyTemplate: return ReadProperty(Session.BeginModifyPropertyDefinition<QueryStripPropertyBlueprint>(aDefinition.Id).Property);
				case ObjectType.ShortScriptPropertyTemplate:
				case ObjectType.MediumScriptPropertyTemplate:
				case ObjectType.LargeScriptPropertyTemplate: return ReadProperty(Session.BeginModifyPropertyDefinition<ScriptPropertyBlueprint>(aDefinition.Id).Property);
				default: return ReadProperty(Session.BeginModifyPropertyDefinition<TextPropertyBlueprint>(aDefinition.Id).Property);
			}
		}

		private void ReadFeatures(TemplateDesignFile aFile)
		{
			foreach (var feature in ObjectsOfType(ObjectType.Feature))
			{
				try
				{
					var bp = Session.BeginModifyFeature(feature);
					var dto = new FeatureDto
					{
						TechnicalName = bp.TechnicalName?.Value ?? feature.GetTechnicalName(),
						DisplayName = ReadText(bp.DisplayName),
						FolderPath = FolderPathOf(feature),
					};
					foreach (var property in bp.Properties ?? new List<PropertyBlueprint>())
						dto.Properties.Add(ReadProperty(property));
					aFile.Features.Add(dto);
				}
				catch (Exception ex)
				{
					aFile.Errors.Add($"Feature {SafeTechnicalName(feature)}: {ex.GetType().Name}: {ex.Message}");
				}
			}
		}

		private void ReadTemplates(TemplateDesignFile aFile)
		{
			foreach (var template in ObjectsOfType(ObjectType.Template))
			{
				try
				{
					var bp = Session.BeginModifyObjectTemplate(template);
					var dto = new TemplateDto
					{
						TechnicalName = bp.TechnicalName?.Value ?? template.GetTechnicalName(),
						DisplayName = ReadText(bp.DisplayName),
						ModelType = TemplateTargetType(template, bp).ToString(),
						FolderPath = FolderPathOf(template),
						Color = FormatColor(bp.Color),
						IconPngBase64 = bp.IconData?.Value is byte[] icon && icon.Length > 0 ? Convert.ToBase64String(icon) : null,
					};
					foreach (var usage in bp.Features ?? new List<FeatureUsageBlueprint>())
					{
						var usageDto = new FeatureUsageDto
						{
							TechnicalName = usage.TechnicalName,
							SortOrder = usage.SortOrder?.Value ?? 0,
						};
						foreach (var property in usage.Properties ?? new List<PropertyBlueprint>())
							usageDto.Properties.Add(ReadProperty(property));
						dto.Features.Add(usageDto);
					}
					aFile.Templates.Add(dto);
				}
				catch (Exception ex)
				{
					aFile.Errors.Add($"Template {SafeTechnicalName(template)}: {ex.GetType().Name}: {ex.Message}");
				}
			}
		}

		/// <summary>
		/// The object type a template applies to. A modify blueprint reports InvalidObjectReference here
		/// (seen on articy 4.4.1), so the template's own ForObjectType property is read first.
		/// </summary>
		private static ObjectType TemplateTargetType(ObjectProxy aTemplate, ObjectTemplateBlueprint aBlueprint)
		{
			try
			{
				var raw = aTemplate[ObjectPropertyNames.ForObjectType];
				if (raw != null)
					return (ObjectType)Convert.ToInt32(raw);
			}
			catch
			{
				// fall through to the blueprint's value
			}
			return aBlueprint?.ModelType ?? ObjectType.InvalidObjectReference;
		}

		private void ReadVariableSets(TemplateDesignFile aFile)
		{
			foreach (var set in ObjectsOfType(ObjectType.VariableSet))
			{
				try
				{
					var dto = new VariableSetDto
					{
						// Variable sets have no technical name; their scripting name is what scripts use.
						TechnicalName = set["ScriptingName"] as string ?? SafeDisplayName(set),
						RawProperties = ReadRawProperties(set),
					};
					foreach (var variable in ChildrenOf(set))
						dto.Variables.Add(ReadRawProperties(variable));
					aFile.VariableSets.Add(dto);
				}
				catch (Exception ex)
				{
					aFile.Errors.Add($"Variable set {SafeTechnicalName(set)}: {ex.GetType().Name}: {ex.Message}");
				}
			}
		}

		/// <summary>
		/// Records the localization and voice-over flags of every built-in text property articy reports,
		/// for every object type. The candidate names are ObjectPropertyNames' constants; a name is kept
		/// for a type when articy describes it as a plain (non-script, non-calculated) text property there.
		/// </summary>
		private void ReadLocalizationSettings(TemplateDesignFile aFile)
		{
			foreach (var (type, name) in BuiltInTextProperties())
			{
				try
				{
					aFile.LocalizationSettings.Add(new LocalizationSettingDto
					{
						ObjectType = type.ToString(),
						Property = name,
						Localized = Session.GetIsLocalizable(type, name),
						VoiceOver = Session.GetIsVoiceOver(type, name),
					});
				}
				catch (Exception ex)
				{
					aFile.Errors.Add($"Localization setting {type}.{name}: {ex.GetType().Name}: {ex.Message}");
				}
			}
		}

		/// <summary>Every (object type, property) pair that is a plain built-in text property.</summary>
		private List<(ObjectType Type, string Name)> BuiltInTextProperties()
		{
			// BBCodeText and MarkupText are calculated views of Text, not properties of their own.
			var names = typeof(ObjectPropertyNames)
				.GetFields(BindingFlags.Public | BindingFlags.Static)
				.Where(f => f.IsLiteral && f.FieldType == typeof(string))
				.Select(f => (string)f.GetRawConstantValue())
				.Where(n => n != ObjectPropertyNames.BBCodeText && n != ObjectPropertyNames.MarkupText)
				.Distinct()
				.ToList();

			var result = new List<(ObjectType, string)>();
			foreach (ObjectType type in Enum.GetValues(typeof(ObjectType)))
			{
				foreach (var name in names)
				{
					ObjectPropertyInfo info;
					try
					{
						info = Session.GetClassPropertyInfo(type, name);
					}
					catch
					{
						continue;
					}

					if (info != null && info.DataType == PropertyDataType.Text && !info.IsCalculated && info.DataSubType != PropertyDataSubType.Script)
						result.Add((type, name));
				}
			}
			return result;
		}

		#endregion

		#region Property reading

		private PropertyDto ReadProperty(PropertyBlueprint aProperty)
		{
			var dto = new PropertyDto
			{
				Kind = aProperty.GetType().Name.Replace("PropertyBlueprint", ""),
				TechnicalName = aProperty.TechnicalName?.Value,
				DisplayName = ReadText(aProperty.DisplayName),
				Tooltip = aProperty.Tooltip?.Value,
				IsMandatory = aProperty.IsMandatory?.Value,
				IsReadOnly = aProperty.IsReadOnly?.Value,
				AddToXmlExport = aProperty.AddToXMLExport?.Value,
				GridX = aProperty.GridX,
				GridY = aProperty.GridY,
				Width = aProperty.Width,
				Height = aProperty.Height,
			};

			if (aProperty.OriginPropertyDefinition != 0)
			{
				var origin = Session.GetObjectById(aProperty.OriginPropertyDefinition);
				dto.FromDefinition = origin != null ? origin.GetTechnicalName() : $"(missing 0x{aProperty.OriginPropertyDefinition:X})";
			}

			switch (aProperty)
			{
				case TextPropertyBlueprint text:
					dto.Size = text.Size.ToString();
					dto.DefaultText = ReadText(text.DefaultValue);
					dto.Placeholder = text.Placeholder?.Value;
					dto.InvalidCharacters = text.InvalidCharacters?.Value;
					dto.MaxLength = text.MaxLength?.Value;
					dto.IsMultiLanguage = text.IsMultiLanguage?.Value;
					dto.HasVoiceOver = text.HasVoiceOver?.Value;
					dto.ShowInFlow = text.ShowInFlow?.Value;
					break;

				case NumberPropertyBlueprint number:
					dto.DefaultNumber = number.DefaultValue?.Value;
					dto.MinimumValue = number.MinimumValue?.Value;
					dto.MaximumValue = number.MaximumValue?.Value;
					dto.Precision = number.Precision?.Value;
					dto.Unit = number.Unit?.Value;
					dto.UseDigitGrouping = number.UseDigitGrouping?.Value;
					dto.ShowInFlow = number.ShowInFlow?.Value;
					break;

				case BooleanPropertyBlueprint boolean:
					dto.DefaultBoolean = boolean.DefaultValue?.Value;
					dto.DisplayAsDropDownList = boolean.DisplayAsDropDownList?.Value;
					dto.ShowInFlow = boolean.ShowInFlow?.Value;
					break;

				case DropDownPropertyBlueprint dropDown:
					dto.DefaultEntryValue = dropDown.DefaultValue?.Value;
					dto.SortByDisplayName = dropDown.SortByDisplayName?.Value;
					dto.IsMultiLanguage = dropDown.IsMultiLanguage?.Value;
					dto.ShowInFlow = dropDown.ShowInFlow?.Value;
					dto.Entries = new List<DropDownEntryDto>();
					foreach (var entry in dropDown.Entries?.Value ?? new List<DropDownPropertyBlueprint.DropDownEntry>())
					{
						dto.Entries.Add(new DropDownEntryDto
						{
							TechnicalName = entry.TechnicalName?.Value,
							DisplayName = ReadText(entry.DisplayName),
							Value = entry.Value?.Value,
							SortIndex = entry.SortIndex?.Value,
						});
					}
					break;

				case ScriptPropertyBlueprint script:
					dto.Size = script.Size.ToString();
					dto.DefaultScript = script.DefaultValue?.Value;
					dto.Placeholder = script.Placeholder?.Value;
					dto.ShowInFlow = script.ShowInFlow?.Value;
					dto.ExpressionType = script.ExpressionType?.Value.ToString();
					break;

				case SlotPropertyBlueprint slot:
					ReadObjectReferenceRules(slot, dto);
					dto.Placeholder = slot.Placeholder?.Value;
					if (slot.DefaultValue?.Value is ObjectProxy slotDefault)
						dto.DefaultObjectReferences = new List<string> { DescribeObject(slotDefault) };
					break;

				case StripPropertyBlueprint strip:
					ReadObjectReferenceRules(strip, dto);
					dto.Placeholder = strip.Placeholder?.Value;
					dto.MaxAmountOfReferences = strip.MaxAmountOfReferences?.Value;
					var stripDefaults = strip.DefaultValue?.Value;
					if (stripDefaults != null && stripDefaults.Count > 0)
						dto.DefaultObjectReferences = stripDefaults.Select(DescribeObject).ToList();
					break;

				case QueryStripPropertyBlueprint queryStrip:
					dto.Query = queryStrip.Query?.Value;
					break;
			}

			return dto;
		}

		private void ReadObjectReferenceRules(BaseObjectReferencePropertyBlueprint aProperty, PropertyDto aDto)
		{
			aDto.SupportedAssetTypes = aProperty.SupportedAssetTypes?.Value.ToString();
			var allowed = aProperty.AllowedObjectTypes?.Value;
			if (allowed == null)
				return;

			aDto.AllowedObjectTypes = new List<AllowedObjectTypeDto>();
			foreach (var pair in allowed)
			{
				var info = pair.Value;
				var dto = new AllowedObjectTypeDto
				{
					ObjectType = pair.Key.ToString(),
					WithoutTemplate = info.WithoutTemplate?.Value,
					WithAnyTemplate = info.WithAnyTemplate?.Value,
					WithSpecificTemplates = info.WithSpecificTemplates?.Value,
				};
				var ids = info.SpecificTemplates?.Value;
				if (ids != null && ids.Count > 0)
				{
					dto.SpecificTemplates = new List<string>();
					foreach (var id in ids)
					{
						var template = Session.GetObjectById(id);
						dto.SpecificTemplates.Add(template != null ? template.GetTechnicalName() : $"(missing 0x{id:X})");
					}
				}
				aDto.AllowedObjectTypes.Add(dto);
			}
		}

		#endregion

		#region Helpers

		private List<ObjectProxy> ObjectsOfType(ObjectType aType)
		{
			return Session.GetObjectsByType(aType) ?? new List<ObjectProxy>();
		}

		/// <summary>Turns a multi-language text into culture name -> text, so it survives the move to another project.</summary>
		private Dictionary<string, string> ReadText(BlueprintMultiLanguageTextBase aText)
		{
			if (aText == null || aText.IsEmpty)
				return null;

			var result = new Dictionary<string, string>();
			foreach (var pair in aText)
			{
				string culture;
				try
				{
					culture = Session.GetLanguage(pair.Key)?.CultureName ?? ("lang" + pair.Key);
				}
				catch
				{
					culture = "lang" + pair.Key;
				}
				result[culture] = pair.Value;
			}
			return result;
		}

		private Dictionary<string, string> ReadRawProperties(ObjectProxy aObject)
		{
			var result = new Dictionary<string, string>();
			foreach (var name in aObject.GetAvailableProperties() ?? new List<string>())
				result[name] = FormatRawValue(aObject, name);
			return result;
		}

		/// <summary>Display names of the folders between Template Design (or Global Variables) and the object.</summary>
		private static List<string> FolderPathOf(ObjectProxy aObject)
		{
			var path = new List<string>();
			var parent = aObject.GetParent();
			while (parent != null && parent.ObjectType != ObjectType.TemplateDesign && parent.ObjectType != ObjectType.GlobalVariables)
			{
				path.Insert(0, SafeDisplayName(parent));
				parent = parent.GetParent();
			}
			return path;
		}

		private static string FormatColor(ObjectCustomizationPropertyValue<Color> aColor)
		{
			if (aColor == null)
				return null;
			var c = aColor.Value;
			return $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
		}

		private static string DescribeObject(ObjectProxy aObject)
		{
			return aObject == null ? "(null)" : $"[{aObject.ObjectType}] {SafeTechnicalName(aObject)} \"{SafeDisplayName(aObject)}\"";
		}

		private static string SafeTechnicalName(ObjectProxy aObject)
		{
			try { return aObject.HasTechnicalName ? aObject.GetTechnicalName() : "(no technical name)"; }
			catch { return "(unreadable)"; }
		}

		private static string SafeDisplayName(ObjectProxy aObject)
		{
			try { return aObject.HasDisplayName ? aObject.GetDisplayName() : ""; }
			catch { return "(unreadable)"; }
		}

		private string AskSavePath(string aTitle, string aFileName, string aFilter)
		{
			var dialog = new SaveFileDialog
			{
				Title = aTitle,
				FileName = aFileName,
				Filter = aFilter,
				OverwritePrompt = true,
			};
			return dialog.ShowDialog() == true ? dialog.FileName : null;
		}

		private static string SanitizeFileName(string aName)
		{
			foreach (var c in Path.GetInvalidFileNameChars())
				aName = aName.Replace(c, '_');
			return aName;
		}

		#endregion
	}
}
