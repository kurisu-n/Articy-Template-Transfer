using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Articy.Api;
using Articy.Api.Data;
using Articy.Api.ObjectCustomization;
using Articy.Api.Plugins;
using Microsoft.Win32;

namespace Kurisu.TemplateTransfer
{
	public partial class Plugin
	{
		// Apply order: languages first so display names can be written in them, and features before
		// the templates that use them.
		private const int OrderVariables = 10;
		private const int OrderFeatures = 20;
		private const int OrderFeatureLocalization = 25;
		private const int OrderTemplates = 30;
		private const int OrderLocalization = 40;

		/// <summary>
		/// Reads a Template Design file, shows what would change in this project, and applies the ticked
		/// items. Matching is by technical name. Nothing is deleted, renamed or overwritten: existing
		/// features and templates only gain what they are missing. Missing languages can be added (opt-in);
		/// existing languages and the main language are never changed.
		/// </summary>
		private void ImportTemplateDesign(MacroCommandDescriptor aDescriptor, List<ObjectProxy> aSelectedObjects)
		{
			RunGuarded("Import Template Design", ImportTemplateDesignBody);
		}

		private void ImportTemplateDesignBody()
		{
			var dialog = new OpenFileDialog
			{
				Title = "Import Template Design",
				Filter = "Template Design (*.json)|*.json",
			};
			if (dialog.ShowDialog() != true)
				return;

			var file = JsonSerializer.Deserialize<TemplateDesignFile>(File.ReadAllText(dialog.FileName));
			if (file == null || file.Format != "Kurisu.TemplateTransfer")
			{
				Session.ShowMessageBox("This file is not a Template Design export.", "Import Template Design", MessageBoxButton.OK, MessageBoxImage.Warning);
				return;
			}

			var items = new List<PlanItem>();
			PlanLanguages(file, items);
			PlanUnsupported(file, items);
			PlanVariables(file, items);
			PlanLocalization(file, items);
			PlanFeatureLocalization(file, items);
			PlanFeatures(file, items);
			PlanTemplates(file, items);

			var summary =
				$"From {file.SourceProjectFolder} (exported {file.ExportedAtUtc}): " +
				$"{items.Count(i => i.Status == PlanStatus.Create)} to create, " +
				$"{items.Count(i => i.Status == PlanStatus.AddTo)} to extend, " +
				$"{items.Count(i => i.Status == PlanStatus.Matches)} already matching, " +
				$"{items.Count(i => i.Status == PlanStatus.Conflict)} conflicts.";

			var window = new ImportPreviewWindow();
			window.Populate(summary, items);
			Session.ShowDialog(window);
			if (!window.Confirmed)
				return;

			var log = new StringBuilder();
			log.AppendLine("Template Design import, " + DateTime.UtcNow.ToString("u"));
			log.AppendLine("File: " + dialog.FileName);
			log.AppendLine("Target project: " + Session.GetProjectFolderPath());
			log.AppendLine();

			int applied = 0, failed = 0;
			foreach (var item in items.Where(i => i.Selectable && i.Selected && i.Apply != null).OrderBy(i => i.Order))
			{
				try
				{
					var result = item.Apply();
					log.AppendLine($"OK    {item.StatusText}: {item.Title}" + (string.IsNullOrEmpty(result) ? "" : "\n      " + result.Replace("\n", "\n      ")));
					applied++;
				}
				catch (Exception ex)
				{
					log.AppendLine($"FAIL  {item.StatusText}: {item.Title}\n      {ex.GetType().Name}: {ex.Message}");
					failed++;
				}
			}

			var logPath = Path.Combine(Path.GetDirectoryName(dialog.FileName) ?? "",
				Path.GetFileNameWithoutExtension(dialog.FileName) + "_import_log.txt");
			File.WriteAllText(logPath, log.ToString(), new UTF8Encoding(true));

			Session.ShowMessageBox(
				$"Applied {applied} item(s), {failed} failed.\n\nLog: {logPath}\n\nCheck Template Design, then save the project if it looks right.",
				"Import Template Design", MessageBoxButton.OK, failed > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
		}

		#region Planning

		private void PlanLanguages(TemplateDesignFile aFile, List<PlanItem> aItems)
		{
			var target = Session.GetTextLanguages() ?? new List<ApiLanguageInfo>();
			var targetPrimary = Session.GetPrimaryLanguage();
			var sourcePrimary = aFile.Languages.FirstOrDefault(l => l.IsPrimary);

			var missing = aFile.Languages.Where(l => FindTargetLanguage(target, l.CultureName) == null).ToList();
			var extra = target.Where(t => !aFile.Languages.Any(s => SameLanguage(s.CultureName, t.CultureName))).ToList();
			var differentPrimary = sourcePrimary != null && targetPrimary != null && !SameLanguage(sourcePrimary.CultureName, targetPrimary.CultureName);
			if (missing.Count == 0 && extra.Count == 0 && !differentPrimary)
				return;

			// The API cannot change the culture of an existing language, but articy's Localization view
			// can (wrench > Predefined). When this project's main language holds text written in the
			// source's main language, relabelling it there is the right fix, so check a sample of
			// dialogue text and say so.
			bool suggestRelabel = false;
			if (differentPrimary && missing.Any(l => SameLanguage(l.CultureName, sourcePrimary.CultureName)))
			{
				var sourceScript = ScriptOfLanguage(sourcePrimary.CultureName);
				var targetScript = ScriptOfLanguage(targetPrimary.CultureName);
				var (sampledScript, lines, matching) = SampleDialogueScript(targetPrimary);

				if (lines > 0 && sourceScript != targetScript && sampledScript == sourceScript)
				{
					suggestRelabel = true;
					aItems.Add(new PlanItem
					{
						Status = PlanStatus.Note,
						Title = $"Relabel {targetPrimary.DisplayName} as {sourcePrimary.DisplayName}?",
						Detail =
							$"{matching} of {lines} sampled dialogue lines in this project's main language, {targetPrimary.DisplayName} ({targetPrimary.CultureName}), are in {sourceScript} script, " +
							$"so the text is probably {sourcePrimary.DisplayName} under the wrong label. This plugin cannot relabel a language, but articy can, keeping all text: " +
							$"cancel, open Localization, click the wrench on {targetPrimary.DisplayName}, choose {sourcePrimary.DisplayName} under Predefined, then run this import again. " +
							"Relabelling also changes the language code this project exports to Unity.",
					});
				}
			}

			if (differentPrimary && !suggestRelabel)
			{
				aItems.Add(new PlanItem
				{
					Status = PlanStatus.Note,
					Title = "Main languages differ",
					Detail = $"The source's main language is {sourcePrimary.DisplayName} ({sourcePrimary.CultureName}); this project's is {targetPrimary.DisplayName} ({targetPrimary.CultureName}). " +
						"The import never changes the main language. Display names are written in this project's main language.",
				});
			}

			// Languages are never added here (Chris, 2026-11-23): adding the source's language first would
			// leave no way to relabel an existing language as it afterwards. They are only listed.
			if (missing.Count > 0)
			{
				aItems.Add(new PlanItem
				{
					Status = PlanStatus.Note,
					Title = "Languages only in the source",
					Detail = string.Join(", ", missing.Select(l => $"{l.DisplayName} ({l.CultureName})")) +
						". This import does not add languages; add or relabel them in articy's Localization view.",
				});
			}

			if (extra.Count > 0)
			{
				aItems.Add(new PlanItem
				{
					Status = PlanStatus.Note,
					Title = "Languages only in this project",
					Detail = string.Join(", ", extra.Select(l => $"{l.DisplayName} ({l.CultureName})")) + " are not in the source. They are kept as they are.",
				});
			}
		}

		/// <summary>
		/// Classifies the letters of a sample of dialogue lines in one language by writing system, so the
		/// preview can tell when a language's text is really written in another one. Returns the most
		/// common script, the number of non-empty lines sampled, and how many of them use that script.
		/// </summary>
		private (string Script, int Lines, int Matching) SampleDialogueScript(ApiLanguageInfo aLanguage)
		{
			var counts = new Dictionary<string, int>();
			int lines = 0;

			foreach (var fragment in ObjectsOfType(ObjectType.DialogueFragment).Take(200))
			{
				string text;
				try
				{
					text = fragment.GetText(TextFormat.Plain, aLanguage.CultureName);
				}
				catch
				{
					continue;
				}

				var script = DominantScript(text);
				if (script == null)
					continue;

				lines++;
				counts[script] = counts.TryGetValue(script, out var n) ? n + 1 : 1;
			}

			if (lines == 0)
				return (null, 0, 0);
			var top = counts.OrderByDescending(p => p.Value).First();
			return (top.Key, lines, top.Value);
		}

		/// <summary>The writing system of a language, read from its own native name (for example "Ελληνικά").</summary>
		private static string ScriptOfLanguage(string aCulture)
		{
			try
			{
				return DominantScript(CultureInfo.GetCultureInfo(aCulture).NativeName);
			}
			catch (CultureNotFoundException)
			{
				return null;
			}
		}

		/// <summary>The writing system most of a text's letters belong to, or null for a text without letters.</summary>
		private static string DominantScript(string aText)
		{
			if (string.IsNullOrEmpty(aText))
				return null;

			var counts = new Dictionary<string, int>();
			foreach (var c in aText)
			{
				if (!char.IsLetter(c))
					continue;
				string script =
					c < 0x0250 ? "Latin" :
					c >= 0x0370 && c < 0x0400 ? "Greek" :
					c >= 0x1F00 && c < 0x2000 ? "Greek" :
					c >= 0x0400 && c < 0x0530 ? "Cyrillic" :
					c >= 0x0590 && c < 0x0600 ? "Hebrew" :
					c >= 0x0600 && c < 0x0700 ? "Arabic" :
					c >= 0x3040 && c < 0x3100 ? "Japanese kana" :
					c >= 0x4E00 && c < 0xA000 ? "CJK" :
					c >= 0xAC00 && c < 0xD7B0 ? "Hangul" :
					"Other";
				counts[script] = counts.TryGetValue(script, out var n) ? n + 1 : 1;
			}
			return counts.Count == 0 ? null : counts.OrderByDescending(p => p.Value).First().Key;
		}

		/// <summary>
		/// One row per built-in property whose localization or voice-over flag differs from the source.
		/// Rows that only turn flags on start ticked. Rows that turn a flag off start unticked: turning
		/// localization or voice-over off may discard the translations or recordings already stored on
		/// that property, which has not been tested.
		/// </summary>
		private void PlanLocalization(TemplateDesignFile aFile, List<PlanItem> aItems)
		{
			if (aFile.LocalizationSettings == null || aFile.LocalizationSettings.Count == 0)
				return;

			int matching = 0, unknown = 0;
			foreach (var setting in aFile.LocalizationSettings)
			{
				if (!Enum.TryParse<ObjectType>(setting.ObjectType, out var type))
				{
					unknown++;
					continue;
				}

				bool localized, voiceOver;
				try
				{
					localized = Session.GetIsLocalizable(type, setting.Property);
					voiceOver = Session.GetIsVoiceOver(type, setting.Property);
				}
				catch
				{
					unknown++;
					continue;
				}

				if (localized == setting.Localized && voiceOver == setting.VoiceOver)
				{
					matching++;
					continue;
				}

				var property = setting.Property;
				var wantLocalized = setting.Localized;
				var wantVoiceOver = setting.VoiceOver;
				aItems.Add(LocalizationRow($"{type}.{property}", localized, voiceOver, wantLocalized, wantVoiceOver, OrderLocalization, () =>
				{
					// Localization must be on before voice-over can be, and voice-over off before localization is.
					if (wantLocalized && !localized)
						Session.SetIsLocalizable(type, property, true);
					if (wantVoiceOver != voiceOver)
						Session.SetIsVoiceOver(type, property, wantVoiceOver);
					if (!wantLocalized && localized)
						Session.SetIsLocalizable(type, property, false);
					return null;
				}));
			}

			if (matching > 0 || unknown > 0)
			{
				aItems.Add(new PlanItem
				{
					Status = PlanStatus.Matches,
					Title = "Built-in localization settings",
					Detail = $"{matching} property setting(s) already match." + (unknown > 0 ? $" {unknown} could not be read here and are skipped." : ""),
				});
			}
		}

		/// <summary>
		/// Localization and voice-over flags of feature properties that exist in both projects. Properties
		/// this import creates take their flags from the file already, so they are not listed here.
		/// </summary>
		private void PlanFeatureLocalization(TemplateDesignFile aFile, List<PlanItem> aItems)
		{
			var features = ObjectsOfType(ObjectType.Feature).ToDictionary(f => f.GetTechnicalName(), f => f);

			foreach (var feature in aFile.Features)
			{
				if (!features.TryGetValue(feature.TechnicalName, out var targetFeature))
					continue;

				var current = Session.BeginModifyFeature(targetFeature);
				foreach (var property in current.Properties ?? new List<PropertyBlueprint>())
				{
					var source = feature.Properties.FirstOrDefault(p => p.TechnicalName == property.TechnicalName?.Value && p.Kind == KindOf(property));
					if (source == null)
						continue;

					bool? localized = null, voiceOver = null;
					if (property is TextPropertyBlueprint text)
					{
						localized = text.IsMultiLanguage?.Value;
						voiceOver = text.HasVoiceOver?.Value;
					}
					else if (property is DropDownPropertyBlueprint dropDown)
					{
						localized = dropDown.IsMultiLanguage?.Value;
					}
					if (localized == null)
						continue;

					var wantLocalized = source.IsMultiLanguage ?? localized.Value;
					var wantVoiceOver = source.HasVoiceOver ?? voiceOver ?? false;
					var haveVoiceOver = voiceOver ?? false;
					if (wantLocalized == localized.Value && wantVoiceOver == haveVoiceOver)
						continue;

					var featureName = feature.TechnicalName;
					var propertyName = source.TechnicalName;
					aItems.Add(LocalizationRow($"{featureName}.{propertyName}", localized.Value, haveVoiceOver, wantLocalized, wantVoiceOver, OrderFeatureLocalization, () =>
					{
						// A fresh blueprint: properties added earlier in this import are already applied.
						var blueprint = Session.BeginModifyFeature(Session.GetObjectByTechName(featureName));
						var target = blueprint[propertyName];
						switch (target)
						{
							case TextPropertyBlueprint t:
								t.IsMultiLanguage = wantLocalized;
								t.HasVoiceOver = wantVoiceOver;
								break;
							case DropDownPropertyBlueprint d:
								d.IsMultiLanguage = wantLocalized;
								break;
							default:
								throw new InvalidOperationException($"{featureName}.{propertyName} is no longer a text or dropdown property.");
						}
						Session.EndFeature(blueprint, new KeepPositionsLayout());
						return null;
					}));
				}
			}
		}

		private static PlanItem LocalizationRow(string aName, bool aLocalized, bool aVoiceOver, bool aWantLocalized, bool aWantVoiceOver, int aOrder, Func<string> aApply)
		{
			var changes = new List<string>();
			if (aLocalized != aWantLocalized)
				changes.Add($"localized {OnOff(aLocalized)} → {OnOff(aWantLocalized)}");
			if (aVoiceOver != aWantVoiceOver)
				changes.Add($"voice-over {OnOff(aVoiceOver)} → {OnOff(aWantVoiceOver)}");

			bool turnsOff = (aLocalized && !aWantLocalized) || (aVoiceOver && !aWantVoiceOver);
			return new PlanItem
			{
				Status = PlanStatus.AddTo,
				Title = $"Localization of {aName}",
				Detail = string.Join(", ", changes) + "." +
					(turnsOff ? " Turning this off may discard the translations or voice-over already stored on it, so it starts unticked." : ""),
				Selectable = true,
				Selected = !turnsOff,
				Order = aOrder,
				Apply = aApply,
			};
		}

		private static string OnOff(bool aValue)
		{
			return aValue ? "on" : "off";
		}

		private void PlanUnsupported(TemplateDesignFile aFile, List<PlanItem> aItems)
		{
			if (aFile.PropertyDefinitions.Count > 0)
			{
				aItems.Add(new PlanItem
				{
					Status = PlanStatus.Note,
					Title = $"{aFile.PropertyDefinitions.Count} property definition(s) not imported",
					Detail = "This version does not create property definitions yet. Properties that use one are created as ordinary properties: "
						+ string.Join(", ", aFile.PropertyDefinitions.Select(d => d.TechnicalName)),
				});
			}
		}

		private void PlanVariables(TemplateDesignFile aFile, List<PlanItem> aItems)
		{
			foreach (var set in aFile.VariableSets)
			{
				var setName = set.TechnicalName;
				var existingSet = Session.GetVariableSetByName(setName);

				var toCreate = new List<Dictionary<string, string>>();
				var conflicts = new List<string>();
				foreach (var variable in set.Variables)
				{
					var name = Unquote(Raw(variable, "ScriptingName"));
					var existing = existingSet != null ? Session.GetGlobalVariable(existingSet, name) : null;
					if (existing == null)
						toCreate.Add(variable);
					else if (Raw(variable, "DataType") != FormatRawValue(existing, "DataType"))
						conflicts.Add($"{name} exists with a different type");
				}

				var names = toCreate.Select(v => $"{Unquote(Raw(v, "ScriptingName"))} ({VariableTypeName(v)}, default {Unquote(Raw(v, "DefaultValue"))})").ToList();
				if (conflicts.Count > 0)
				{
					aItems.Add(new PlanItem
					{
						Status = PlanStatus.Conflict,
						Title = $"Variable set {setName}",
						Detail = string.Join("; ", conflicts) + ". Those variables are left as they are.",
					});
				}

				if (toCreate.Count == 0)
				{
					if (conflicts.Count == 0)
						aItems.Add(new PlanItem { Status = PlanStatus.Matches, Title = $"Variable set {setName}", Detail = $"{set.Variables.Count} variable(s) already present." });
					continue;
				}

				aItems.Add(new PlanItem
				{
					Status = existingSet == null ? PlanStatus.Create : PlanStatus.AddTo,
					Title = $"Variable set {setName}",
					Detail = (existingSet == null ? "New set with: " : "Add: ") + string.Join(", ", names),
					Selectable = true,
					Selected = true,
					Order = OrderVariables,
					Apply = () =>
					{
						var target = Session.GetVariableSetByName(setName) ?? Session.CreateVariableSet(setName, Unquote(Raw(set.RawProperties, "Text")) ?? "");
						foreach (var variable in toCreate)
							CreateVariable(target, variable);
						return string.Join(", ", names);
					},
				});
			}
		}

		private void PlanFeatures(TemplateDesignFile aFile, List<PlanItem> aItems)
		{
			var existing = ObjectsOfType(ObjectType.Feature).ToDictionary(f => f.GetTechnicalName(), f => f);

			foreach (var feature in aFile.Features)
			{
				if (!existing.TryGetValue(feature.TechnicalName, out var targetFeature))
				{
					aItems.Add(new PlanItem
					{
						Status = PlanStatus.Create,
						Title = $"Feature {feature.TechnicalName} \"{FirstText(feature.DisplayName)}\"",
						Detail = "Properties: " + string.Join(", ", feature.Properties.Select(DescribeProperty)),
						Selectable = true,
						Selected = true,
						Order = OrderFeatures,
						Apply = () => CreateFeature(aFile, feature),
					});
					continue;
				}

				// Read the target feature through a modify blueprint. Measured on articy 4.4.1: a blueprint
				// that is never ended leaves the project unchanged, so this is safe if the user cancels.
				var blueprint = Session.BeginModifyFeature(targetFeature);
				var targetProperties = (blueprint.Properties ?? new List<PropertyBlueprint>())
					.Where(p => p.TechnicalName?.Value != null)
					.ToDictionary(p => p.TechnicalName.Value, p => p);

				var toAdd = new List<PropertyDto>();
				var conflicts = new List<string>();
				foreach (var property in feature.Properties)
				{
					if (!targetProperties.TryGetValue(property.TechnicalName, out var targetProperty))
						toAdd.Add(property);
					else if (KindOf(targetProperty) != property.Kind)
						conflicts.Add($"{property.TechnicalName} is {KindOf(targetProperty)} here but {property.Kind} in the source");
				}

				if (conflicts.Count > 0)
				{
					aItems.Add(new PlanItem
					{
						Status = PlanStatus.Conflict,
						Title = $"Feature {feature.TechnicalName}",
						Detail = string.Join("; ", conflicts) + ". Those properties are left as they are.",
					});
				}

				if (toAdd.Count == 0)
				{
					if (conflicts.Count == 0)
						aItems.Add(new PlanItem { Status = PlanStatus.Matches, Title = $"Feature {feature.TechnicalName}", Detail = $"All {feature.Properties.Count} properties present." });
					continue;
				}

				aItems.Add(new PlanItem
				{
					Status = PlanStatus.AddTo,
					Title = $"Feature {feature.TechnicalName} \"{FirstText(feature.DisplayName)}\"",
					Detail = "Add properties: " + string.Join(", ", toAdd.Select(DescribeProperty)),
					Selectable = true,
					Selected = true,
					Order = OrderFeatures,
					Apply = () => AddPropertiesToFeature(aFile, blueprint, toAdd),
				});
			}
		}

		private void PlanTemplates(TemplateDesignFile aFile, List<PlanItem> aItems)
		{
			var existing = ObjectsOfType(ObjectType.Template).ToDictionary(t => t.GetTechnicalName(), t => t);

			foreach (var template in aFile.Templates)
			{
				if (!Enum.TryParse<ObjectType>(template.ModelType, out var modelType) || modelType == ObjectType.InvalidObjectReference)
				{
					aItems.Add(new PlanItem
					{
						Status = PlanStatus.Conflict,
						Title = $"Template {template.TechnicalName}",
						Detail = $"The file does not say which object type this template is for (\"{template.ModelType}\"). Re-export with version 0.2.0 or later.",
					});
					continue;
				}

				var featureNames = template.Features.OrderBy(f => f.SortOrder).Select(f => f.TechnicalName).ToList();

				if (!existing.TryGetValue(template.TechnicalName, out var targetTemplate))
				{
					aItems.Add(new PlanItem
					{
						Status = PlanStatus.Create,
						Title = $"Template {template.TechnicalName} \"{FirstText(template.DisplayName)}\" for {modelType}",
						Detail = "Features: " + string.Join(", ", featureNames),
						Selectable = true,
						Selected = true,
						Order = OrderTemplates,
						Apply = () => CreateTemplate(aFile, template, modelType),
					});
					continue;
				}

				var targetType = TemplateTargetType(targetTemplate, null);
				if (targetType != modelType)
				{
					aItems.Add(new PlanItem
					{
						Status = PlanStatus.Conflict,
						Title = $"Template {template.TechnicalName}",
						Detail = $"It is for {targetType} here but for {modelType} in the source. Left as it is.",
					});
					continue;
				}

				var blueprint = Session.BeginModifyObjectTemplate(targetTemplate);
				var present = new HashSet<string>((blueprint.Features ?? new List<FeatureUsageBlueprint>()).Select(u => u.TechnicalName));
				var missing = template.Features.Where(u => !present.Contains(u.TechnicalName)).OrderBy(u => u.SortOrder).ToList();

				if (missing.Count == 0)
				{
					aItems.Add(new PlanItem { Status = PlanStatus.Matches, Title = $"Template {template.TechnicalName}", Detail = "All features present: " + string.Join(", ", featureNames) });
					continue;
				}

				aItems.Add(new PlanItem
				{
					Status = PlanStatus.AddTo,
					Title = $"Template {template.TechnicalName} \"{FirstText(template.DisplayName)}\"",
					Detail = "Add features: " + string.Join(", ", missing.Select(u => u.TechnicalName)),
					Selectable = true,
					Selected = true,
					Order = OrderTemplates,
					Apply = () => AddFeaturesToTemplate(aFile, blueprint, missing),
				});
			}
		}

		#endregion

		#region Applying

		private string CreateFeature(TemplateDesignFile aFile, FeatureDto aFeature)
		{
			var notes = new List<string>();
			var blueprint = Session.BeginNewFeature();
			blueprint.TechnicalName = aFeature.TechnicalName;
			blueprint.DisplayName = BuildText(aFile, aFeature.DisplayName, aFeature.TechnicalName);

			foreach (var property in aFeature.Properties)
			{
				var added = AddProperty(blueprint, property);
				ApplyProperty(aFile, added, property, true, notes);
				added.SetPosition(property.GridX, property.GridY);
			}

			Session.EndFeature(blueprint, new KeepPositionsLayout());
			return string.Join("\n", notes);
		}

		private string AddPropertiesToFeature(TemplateDesignFile aFile, FeatureDescriptorBlueprint aBlueprint, List<PropertyDto> aProperties)
		{
			var notes = new List<string>();

			// Place the new properties below everything already in the feature, keeping their layout
			// relative to each other, so they cannot collide with the existing grid.
			var existing = aBlueprint.Properties ?? new List<PropertyBlueprint>();
			int baseRow = existing.Count == 0 ? 0 : existing.Max(p => p.GridY + p.Height);
			int sourceTop = aProperties.Min(p => p.GridY);

			foreach (var property in aProperties)
			{
				var added = AddProperty(aBlueprint, property);
				ApplyProperty(aFile, added, property, true, notes);
				added.SetPosition(property.GridX, baseRow + property.GridY - sourceTop);
			}

			Session.EndFeature(aBlueprint, new KeepPositionsLayout());
			return string.Join("\n", notes);
		}

		private string CreateTemplate(TemplateDesignFile aFile, TemplateDto aTemplate, ObjectType aModelType)
		{
			var notes = new List<string>();
			var blueprint = Session.BeginNewObjectTemplate(aModelType);
			blueprint.TechnicalName = aTemplate.TechnicalName;
			blueprint.DisplayName = BuildText(aFile, aTemplate.DisplayName, aTemplate.TechnicalName);

			var color = ParseColor(aTemplate.Color);
			if (color.HasValue)
				blueprint.Color = color.Value;
			if (!string.IsNullOrEmpty(aTemplate.IconPngBase64))
				blueprint.IconData = Convert.FromBase64String(aTemplate.IconPngBase64);

			AddUsages(aFile, blueprint, aTemplate.Features.OrderBy(f => f.SortOrder).ToList(), 0, notes);
			Session.EndObjectTemplate(blueprint);
			return string.Join("\n", notes);
		}

		private string AddFeaturesToTemplate(TemplateDesignFile aFile, ObjectTemplateBlueprint aBlueprint, List<FeatureUsageDto> aUsages)
		{
			var notes = new List<string>();
			var existing = aBlueprint.Features ?? new List<FeatureUsageBlueprint>();
			int nextSort = existing.Count == 0 ? 0 : existing.Max(u => u.SortOrder?.Value ?? 0) + 1;

			AddUsages(aFile, aBlueprint, aUsages, nextSort, notes);
			Session.EndObjectTemplate(aBlueprint);
			return string.Join("\n", notes);
		}

		/// <summary>
		/// Adds feature usages to a template blueprint, looking each feature up by technical name in this
		/// project (it may have been created earlier in this same import). Template-level values that
		/// differ from the feature's own are applied where articy allows them at template level.
		/// </summary>
		private void AddUsages(TemplateDesignFile aFile, ObjectTemplateBlueprint aBlueprint, List<FeatureUsageDto> aUsages, int aFirstSortOrder, List<string> aNotes)
		{
			var features = ObjectsOfType(ObjectType.Feature).ToDictionary(f => f.GetTechnicalName(), f => f);
			int sort = aFirstSortOrder;

			foreach (var usage in aUsages)
			{
				if (!features.TryGetValue(usage.TechnicalName, out var feature))
				{
					aNotes.Add($"Skipped feature {usage.TechnicalName}: it does not exist in this project (was it unticked?).");
					continue;
				}

				var added = aBlueprint.AddFeature(feature);
				added.SortOrder = sort++;

				var featureDto = aFile.Features.FirstOrDefault(f => f.TechnicalName == usage.TechnicalName);
				if (featureDto == null)
					continue;

				foreach (var property in usage.Properties)
				{
					var defaults = featureDto.Properties.FirstOrDefault(p => p.TechnicalName == property.TechnicalName);
					if (defaults == null || SameTemplateLevelValues(defaults, property))
						continue;

					try
					{
						var target = added[property.TechnicalName];
						if (target != null)
							ApplyTemplateLevelValues(aFile, target, property);
					}
					catch (Exception ex)
					{
						aNotes.Add($"Template-level value of {usage.TechnicalName}.{property.TechnicalName} not applied: {ex.Message}");
					}
				}
			}
		}

		private static PropertyBlueprint AddProperty(FeatureDescriptorBlueprint aFeature, PropertyDto aProperty)
		{
			switch (aProperty.Kind)
			{
				case "Text": return aFeature.AddProperty<TextPropertyBlueprint>();
				case "Number": return aFeature.AddProperty<NumberPropertyBlueprint>();
				case "Boolean": return aFeature.AddProperty<BooleanPropertyBlueprint>();
				case "DropDown": return aFeature.AddProperty<DropDownPropertyBlueprint>();
				case "Script": return aFeature.AddProperty<ScriptPropertyBlueprint>();
				case "Slot": return aFeature.AddProperty<SlotPropertyBlueprint>();
				case "Strip": return aFeature.AddProperty<StripPropertyBlueprint>();
				case "QueryStrip": return aFeature.AddProperty<QueryStripPropertyBlueprint>();
				default: throw new InvalidOperationException($"Unknown property kind '{aProperty.Kind}' for {aProperty.TechnicalName}.");
			}
		}

		/// <summary>Copies every recorded setting of a property onto a new property blueprint.</summary>
		private void ApplyProperty(TemplateDesignFile aFile, PropertyBlueprint aTarget, PropertyDto aSource, bool aIsNew, List<string> aNotes)
		{
			if (aIsNew)
				aTarget.TechnicalName = aSource.TechnicalName;
			aTarget.DisplayName = BuildText(aFile, aSource.DisplayName, aSource.TechnicalName);
			if (aSource.Tooltip != null) aTarget.Tooltip = aSource.Tooltip;
			if (aSource.IsMandatory.HasValue) aTarget.IsMandatory = aSource.IsMandatory.Value;
			if (aSource.IsReadOnly.HasValue) aTarget.IsReadOnly = aSource.IsReadOnly.Value;
			if (aSource.AddToXmlExport.HasValue) aTarget.AddToXMLExport = aSource.AddToXmlExport.Value;

			switch (aTarget)
			{
				case TextPropertyBlueprint text:
					if (aSource.Size != null) text.Size = (TextPropertyBlueprint.TextPropertySizes)Enum.Parse(typeof(TextPropertyBlueprint.TextPropertySizes), aSource.Size);
					if (aSource.DefaultText != null) text.DefaultValue = BuildText(aFile, aSource.DefaultText, null);
					if (aSource.Placeholder != null) text.Placeholder = aSource.Placeholder;
					if (aSource.InvalidCharacters != null) text.InvalidCharacters = aSource.InvalidCharacters;
					if (aSource.MaxLength.HasValue) text.MaxLength = aSource.MaxLength.Value;
					if (aSource.IsMultiLanguage.HasValue) text.IsMultiLanguage = aSource.IsMultiLanguage.Value;
					if (aSource.HasVoiceOver.HasValue) text.HasVoiceOver = aSource.HasVoiceOver.Value;
					if (aSource.ShowInFlow.HasValue) text.ShowInFlow = aSource.ShowInFlow.Value;
					break;

				case NumberPropertyBlueprint number:
					if (aSource.DefaultNumber.HasValue) number.DefaultValue = aSource.DefaultNumber.Value;
					if (aSource.MinimumValue.HasValue) number.MinimumValue = aSource.MinimumValue.Value;
					if (aSource.MaximumValue.HasValue) number.MaximumValue = aSource.MaximumValue.Value;
					if (aSource.Precision.HasValue) number.Precision = aSource.Precision.Value;
					if (aSource.Unit != null) number.Unit = aSource.Unit;
					if (aSource.UseDigitGrouping.HasValue) number.UseDigitGrouping = aSource.UseDigitGrouping.Value;
					if (aSource.ShowInFlow.HasValue) number.ShowInFlow = aSource.ShowInFlow.Value;
					break;

				case BooleanPropertyBlueprint boolean:
					if (aSource.DefaultBoolean.HasValue) boolean.DefaultValue = aSource.DefaultBoolean.Value;
					if (aSource.DisplayAsDropDownList.HasValue) boolean.DisplayAsDropDownList = aSource.DisplayAsDropDownList.Value;
					if (aSource.ShowInFlow.HasValue) boolean.ShowInFlow = aSource.ShowInFlow.Value;
					break;

				case DropDownPropertyBlueprint dropDown:
					if (aSource.SortByDisplayName.HasValue) dropDown.SortByDisplayName = aSource.SortByDisplayName.Value;
					if (aSource.IsMultiLanguage.HasValue) dropDown.IsMultiLanguage = aSource.IsMultiLanguage.Value;
					if (aSource.ShowInFlow.HasValue) dropDown.ShowInFlow = aSource.ShowInFlow.Value;
					foreach (var entry in aSource.Entries ?? new List<DropDownEntryDto>())
					{
						var added = dropDown.AddDropDownEntry(FirstText(entry.DisplayName) ?? entry.TechnicalName, entry.TechnicalName, entry.Value, entry.SortIndex);
						added.DisplayName = BuildText(aFile, entry.DisplayName, entry.TechnicalName);
					}
					// -1 means no default entry.
					if (aSource.DefaultEntryValue.HasValue && aSource.DefaultEntryValue.Value >= 0)
						dropDown.DefaultValue = aSource.DefaultEntryValue.Value;
					break;

				case ScriptPropertyBlueprint script:
					if (aSource.Size != null) script.Size = (ScriptPropertyBlueprint.ScriptPropertySizes)Enum.Parse(typeof(ScriptPropertyBlueprint.ScriptPropertySizes), aSource.Size);
					if (aSource.DefaultScript != null) script.DefaultValue = aSource.DefaultScript;
					if (aSource.Placeholder != null) script.Placeholder = aSource.Placeholder;
					if (aSource.ShowInFlow.HasValue) script.ShowInFlow = aSource.ShowInFlow.Value;
					if (aSource.ExpressionType != null)
						script.ExpressionType = (ScriptPropertyBlueprint.ScriptPropertyExpressionTypes)Enum.Parse(typeof(ScriptPropertyBlueprint.ScriptPropertyExpressionTypes), aSource.ExpressionType);
					break;

				case SlotPropertyBlueprint slot:
					ApplyObjectReferenceRules(slot, aSource, aNotes);
					if (aSource.Placeholder != null) slot.Placeholder = aSource.Placeholder;
					break;

				case StripPropertyBlueprint strip:
					ApplyObjectReferenceRules(strip, aSource, aNotes);
					if (aSource.Placeholder != null) strip.Placeholder = aSource.Placeholder;
					if (aSource.MaxAmountOfReferences.HasValue) strip.MaxAmountOfReferences = aSource.MaxAmountOfReferences.Value;
					break;

				case QueryStripPropertyBlueprint queryStrip:
					if (aSource.Query != null) queryStrip.Query = aSource.Query;
					break;
			}

			if (aSource.DefaultObjectReferences != null && aSource.DefaultObjectReferences.Count > 0)
				aNotes.Add($"{aSource.TechnicalName}: default object(s) not carried over (they belong to the source project): {string.Join(", ", aSource.DefaultObjectReferences)}");
		}

		private void ApplyObjectReferenceRules(BaseObjectReferencePropertyBlueprint aTarget, PropertyDto aSource, List<string> aNotes)
		{
			if (aSource.SupportedAssetTypes != null && Enum.TryParse<ObjectTypeAssetReferences>(aSource.SupportedAssetTypes, out var assets))
				aTarget.SupportedAssetTypes = assets;

			if (aSource.AllowedObjectTypes == null)
				return;

			// Start from nothing allowed, then allow exactly what the source allowed.
			aTarget.OverrideAndUnsetAll();
			var templates = ObjectsOfType(ObjectType.Template).ToDictionary(t => t.GetTechnicalName(), t => t);

			foreach (var allowed in aSource.AllowedObjectTypes)
			{
				if (!Enum.TryParse<ObjectType>(allowed.ObjectType, out var type))
				{
					aNotes.Add($"{aSource.TechnicalName}: unknown object type {allowed.ObjectType} skipped.");
					continue;
				}

				var info = aTarget.ModifyObjectTypeReference(type);
				if (allowed.WithoutTemplate.HasValue) info.WithoutTemplate = allowed.WithoutTemplate.Value;
				if (allowed.WithAnyTemplate.HasValue) info.WithAnyTemplate = allowed.WithAnyTemplate.Value;
				if (allowed.WithSpecificTemplates.HasValue) info.WithSpecificTemplates = allowed.WithSpecificTemplates.Value;

				foreach (var name in allowed.SpecificTemplates ?? new List<string>())
				{
					if (templates.TryGetValue(name, out var template))
						info.SpecificTemplates.Value.Add(template.Id);
					else
						aNotes.Add($"{aSource.TechnicalName}: allowed template {name} does not exist here yet; add it by hand after the import.");
				}
			}
		}

		/// <summary>Values a template may set differently from its feature's defaults.</summary>
		private static bool SameTemplateLevelValues(PropertyDto aFeature, PropertyDto aTemplate)
		{
			return aFeature.IsMandatory == aTemplate.IsMandatory
				&& aFeature.IsReadOnly == aTemplate.IsReadOnly
				&& aFeature.Tooltip == aTemplate.Tooltip
				&& aFeature.DefaultBoolean == aTemplate.DefaultBoolean
				&& aFeature.DefaultNumber == aTemplate.DefaultNumber
				&& aFeature.DefaultEntryValue == aTemplate.DefaultEntryValue
				&& aFeature.DefaultScript == aTemplate.DefaultScript
				&& JsonSerializer.Serialize(aFeature.DefaultText) == JsonSerializer.Serialize(aTemplate.DefaultText);
		}

		private void ApplyTemplateLevelValues(TemplateDesignFile aFile, PropertyBlueprint aTarget, PropertyDto aSource)
		{
			if (aSource.IsMandatory.HasValue) aTarget.IsMandatory = aSource.IsMandatory.Value;
			if (aSource.IsReadOnly.HasValue) aTarget.IsReadOnly = aSource.IsReadOnly.Value;
			if (aSource.Tooltip != null) aTarget.Tooltip = aSource.Tooltip;

			switch (aTarget)
			{
				case TextPropertyBlueprint text when aSource.DefaultText != null:
					text.DefaultValue = BuildText(aFile, aSource.DefaultText, null);
					break;
				case NumberPropertyBlueprint number when aSource.DefaultNumber.HasValue:
					number.DefaultValue = aSource.DefaultNumber.Value;
					break;
				case BooleanPropertyBlueprint boolean when aSource.DefaultBoolean.HasValue:
					boolean.DefaultValue = aSource.DefaultBoolean.Value;
					break;
				case DropDownPropertyBlueprint dropDown when aSource.DefaultEntryValue.HasValue && aSource.DefaultEntryValue.Value >= 0:
					dropDown.DefaultValue = aSource.DefaultEntryValue.Value;
					break;
				case ScriptPropertyBlueprint script when aSource.DefaultScript != null:
					script.DefaultValue = aSource.DefaultScript;
					break;
			}
		}

		private void CreateVariable(ObjectProxy aSet, Dictionary<string, string> aVariable)
		{
			var name = Unquote(Raw(aVariable, "ScriptingName"));
			var description = Unquote(Raw(aVariable, "Description")) ?? "";
			var defaultValue = Unquote(Raw(aVariable, "DefaultValue")) ?? "";

			switch (VariableTypeName(aVariable))
			{
				case "Boolean":
					Session.CreateGlobalVariable(aSet, name, string.Equals(defaultValue, "true", StringComparison.OrdinalIgnoreCase), description);
					break;
				case "Integer":
					int.TryParse(defaultValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number);
					Session.CreateGlobalVariable(aSet, name, number, description);
					break;
				default:
					Session.CreateGlobalVariable(aSet, name, defaultValue, description);
					break;
			}
		}

		#endregion

		#region Import helpers

		/// <summary>
		/// Builds a multi-language text for this project. Each language here takes the source text in the
		/// same language (matched on the two-letter code, so "el" matches "el-GR"). This project's main
		/// language falls back to the source's main-language text, so a name never comes out empty.
		/// </summary>
		private BlueprintMultiLanguageText BuildText(TemplateDesignFile aFile, Dictionary<string, string> aText, string aFallback)
		{
			var result = new BlueprintMultiLanguageText();
			var targetLanguages = Session.GetTextLanguages() ?? new List<ApiLanguageInfo>();
			var primary = Session.GetPrimaryLanguage();

			if (aText != null)
			{
				foreach (var language in targetLanguages)
				{
					var match = aText.FirstOrDefault(p => SameLanguage(p.Key, language.CultureName));
					if (match.Key != null)
						result.SetText(language, match.Value);
				}
			}

			if (primary != null && !HasTextFor(aText, primary.CultureName))
			{
				var sourcePrimary = aFile.Languages.FirstOrDefault(l => l.IsPrimary)?.CultureName;
				string text = null;
				if (aText != null && sourcePrimary != null)
					text = aText.FirstOrDefault(p => SameLanguage(p.Key, sourcePrimary)).Value;
				text ??= aText?.Values.FirstOrDefault() ?? aFallback;
				if (text != null)
					result.SetText(primary, text);
			}

			return result;
		}

		private static bool HasTextFor(Dictionary<string, string> aText, string aCulture)
		{
			return aText != null && aText.Keys.Any(k => SameLanguage(k, aCulture));
		}

		private static ApiLanguageInfo FindTargetLanguage(List<ApiLanguageInfo> aTarget, string aCulture)
		{
			return aTarget.FirstOrDefault(l => SameLanguage(l.CultureName, aCulture));
		}

		/// <summary>Languages match when their two-letter codes match: "en" and "en-US" are the same language here.</summary>
		private static bool SameLanguage(string aA, string aB)
		{
			if (string.IsNullOrEmpty(aA) || string.IsNullOrEmpty(aB))
				return false;
			return string.Equals(aA.Split('-')[0], aB.Split('-')[0], StringComparison.OrdinalIgnoreCase);
		}

		private static string FirstText(Dictionary<string, string> aText)
		{
			return aText?.Values.FirstOrDefault();
		}

		private static string KindOf(PropertyBlueprint aProperty)
		{
			return aProperty.GetType().Name.Replace("PropertyBlueprint", "");
		}

		private static string DescribeProperty(PropertyDto aProperty)
		{
			return $"{aProperty.TechnicalName} ({aProperty.Kind})";
		}

		private static string Raw(Dictionary<string, string> aRaw, string aKey)
		{
			return aRaw != null && aRaw.TryGetValue(aKey, out var value) ? value : null;
		}

		/// <summary>Undoes the quoting FormatRawValue applies to strings in the export.</summary>
		private static string Unquote(string aValue)
		{
			if (aValue == null || aValue == "(null)")
				return null;
			if (aValue.Length >= 2 && aValue[0] == '"' && aValue[aValue.Length - 1] == '"')
				aValue = aValue.Substring(1, aValue.Length - 2);
			return aValue.Replace("\\r", "\r").Replace("\\n", "\n");
		}

		private static string VariableTypeName(Dictionary<string, string> aVariable)
		{
			// The export records DataType as the number of articy's VariableType enum:
			// 0 Integer, 1 Boolean, 2 String.
			switch (Raw(aVariable, "DataType"))
			{
				case "0": case "Integer": return "Integer";
				case "1": case "Boolean": return "Boolean";
				default: return "String";
			}
		}

		private static Color? ParseColor(string aColor)
		{
			if (string.IsNullOrEmpty(aColor))
				return null;
			try
			{
				return (Color)ColorConverter.ConvertFromString(aColor);
			}
			catch
			{
				return null;
			}
		}

		#endregion
	}
}
