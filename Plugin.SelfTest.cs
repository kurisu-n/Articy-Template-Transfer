using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using Articy.Api;
using Articy.Api.Plugins;

namespace Kurisu.TemplateTransfer
{
    public partial class Plugin
    {
        /// <summary>
        /// Exports this project's Template Design, writes it to JSON, reads it back, and plans an import of
        /// it into this same project. Every item must plan as "already matches", and the file must survive
        /// the JSON round trip unchanged. Nothing is applied, so the project is not changed; this
        /// exercises every reader and planner in one click.
        /// </summary>
        private void RunTemplateSelfTest(MacroCommandDescriptor aDescriptor, List<ObjectProxy> aSelectedObjects)
        {
            RunGuarded("Template Transfer Self-Test", RunTemplateSelfTestBody);
        }

        private void RunTemplateSelfTestBody()
        {
            var report = new StringBuilder();
            int passed = 0, failed = 0;
            void Check(bool aOk, string aWhat)
            {
                report.AppendLine((aOk ? "PASS  " : "FAIL  ") + aWhat);
                if (aOk) passed++; else failed++;
            }

            var work = Path.Combine(Path.GetTempPath(), "Kurisu.TemplateSelfTest", DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            Directory.CreateDirectory(work);
            report.AppendLine($"Template Transfer self-test, {DateTime.Now:u}");
            // The code that actually ran: articy keeps an already-loaded plugin running until it restarts.
            report.AppendLine($"Plugin code: {typeof(Plugin).Assembly.GetName().Version} (installed manifest: {Manifest?.Version})");
            report.AppendLine($"Project: {Session.GetProjectFolderPath()}");
            report.AppendLine();

            var file = new TemplateDesignFile
            {
                PluginVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString(),
                SourceProjectFolder = Session.GetProjectFolderPath(),
                ExportedAtUtc = DateTime.UtcNow.ToString("u"),
            };
            ReadLanguages(file);
            ReadPropertyDefinitions(file);
            ReadFeatures(file);
            ReadTemplates(file);
            ReadVariableSets(file);
            ReadLocalizationSettings(file);

            report.AppendLine($"      read {file.Features.Count} features, {file.Templates.Count} templates, {file.PropertyDefinitions.Count} property definitions, " +
                $"{file.VariableSets.Count} variable sets, {file.LocalizationSettings.Count} localization settings, {file.Languages.Count} languages");
            Check(file.Errors.Count == 0, $"export: no read errors ({file.Errors.Count})");
            foreach (var error in file.Errors.Take(10))
                report.AppendLine("      " + error);
            Check(file.Templates.All(t => t.ModelType != ObjectType.InvalidObjectReference.ToString()), "export: every template knows its object type");

            // JSON round trip: what is written must read back to the same thing.
            var options = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
            var json = JsonSerializer.Serialize(file, options);
            File.WriteAllText(Path.Combine(work, "export.json"), json);
            var reread = JsonSerializer.Deserialize<TemplateDesignFile>(json);
            Check(JsonSerializer.Serialize(reread, options) == json, "json: the file reads back identical");

            // Plan an import of this project's own export into itself.
            var items = new List<PlanItem>();
            PlanLanguages(reread, items);
            PlanUnsupported(reread, items);
            PlanVariables(reread, items);
            PlanLocalization(reread, items);
            PlanFeatureLocalization(reread, items);
            PlanFeatures(reread, items);
            PlanTemplates(reread, items);

            var actionable = items.Where(i => i.Status is PlanStatus.Create or PlanStatus.AddTo or PlanStatus.Conflict).ToList();
            Check(actionable.Count == 0, $"self-import: everything already matches ({actionable.Count} items would change or conflict)");
            foreach (var item in actionable.Take(15))
                report.AppendLine($"      {item.StatusText}: {item.Title}: {item.Detail}");
            report.AppendLine("      " + string.Join(", ", items.GroupBy(i => i.StatusText).Select(g => $"{g.Count()} {g.Key}")));

            report.AppendLine();
            report.AppendLine($"{passed} passed, {failed} failed");
            var reportPath = Path.Combine(work, "TemplateSelfTest_report.txt");
            File.WriteAllText(reportPath, report.ToString(), new UTF8Encoding(true));
            Session.ShowMessageBox($"{passed} passed, {failed} failed.\n\nReport: {reportPath}\n\n{report}", "Template Transfer Self-Test",
                MessageBoxButton.OK, failed > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
        }
    }
}
