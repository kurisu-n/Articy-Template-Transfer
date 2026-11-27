# Articy Template Design Transfer

An articy:draft X macro plugin that copies Template Design (features, property definitions and object
templates) from one project into another. articy itself can only import another project's Template
Design when a new project is created; this plugin does it for a project that already exists.
Internal plugin id: `Kurisu.TemplateTransfer`.

The transfer goes through a JSON file: export in the source project, import in the target. Everything
in the file is keyed by technical name, never by object id, because ids differ between projects.

## Status: 0.3.2

The export reads templates through articy's *modify* blueprints and never applies them. The API has
no way to cancel a blueprint, so this was tested on 2026-11-23 (articy 4.4.1): an export leaves every
project file byte-identical and raises no save prompt. Raw object reads cannot replace blueprints:
they show a feature's name and id but none of its properties.

Languages are never added or changed: adding the source's language first would leave no way to
relabel an existing one as it afterwards. When a sample of dialogue shows this project's main-language
text is really written in the source's main language (Greek text under English, say), the preview
advises relabelling it in articy's Localization view (wrench > Predefined), which keeps all text.

Localization settings travel: whether each built-in text property (per object type) and each feature
property is localized and has voice-over. Import rows that turn a flag off start unticked, since that
may discard stored translations or recordings.

Builds against Articy.MDK 2.4.1, which matches articy 4.4.1 call for call.

Not yet supported: creating property definitions.

Commands, under **Firecrest Roost: Template Transfer** in the ribbon:

- **Dump Template Design (read only)**: writes every object under Template Design and Global Variables,
  with all of its raw properties, to a text file. Reads through `ObjectProxy` only, no blueprints.
- **Export Template Design...**: writes features, property definitions, templates, languages and
  variable sets to JSON, reading through blueprints.
- **Import Template Design...**: previews what the file would change in this project, one row per
  item with a checkbox, and applies the ticked ones. Creates missing features, templates and global
  variables; adds missing properties to existing features and missing features to existing templates.
  Matching is by technical name. Nothing is deleted, renamed or overwritten. Writes a log beside the file.

## Build

```bash
dotnet build -c Release
```

Output lands in `bin/Release/`. A `.mdk` is a plain zip of that folder's files; packaged builds go in
`releases/`.
