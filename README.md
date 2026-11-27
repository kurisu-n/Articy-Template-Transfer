# Articy Template Design Transfer

An articy:draft X plugin that copies Template Design, the features, properties and object templates a project is built on, from one project into another that already exists. Internal plugin id: `Kurisu.TemplateTransfer`.

## What it is for

The plugin is for keeping several projects on the same template set. articy can take another project's Template Design only when a new project is created from it, so a project that already exists has no way to receive features or templates added elsewhere, short of rebuilding each one by hand. This plugin carries them across.

The transfer goes through a JSON file, in two steps:

1. **In the source project**, [Export Template Design...](#export) writes its Template Design to the file.
2. **In the target project**, [Import Template Design...](#import) shows what the file would add, one row per item, and adds the rows you tick.

Everything in the file is matched by technical name, never by object id, because ids differ from one project to the next.

## Installation

Download the latest `.mdk` from the [Releases page](https://github.com/kurisu-n/Articy-Template-Transfer/releases/latest) (every earlier build is in [`releases/`](./releases)) and install it through articy:draft X's **Package Manager**, the usual way a plugin is installed (articy's [Packaging a plugin](https://www.articy.com/adxdevkit/html/packaging_a_plugin.htm) page covers it). The commands appear in the ribbon under **Firecrest Roost: Template Transfer**.

## Export

Export writes the project's features, property definitions, templates, languages and global variable sets to a JSON file. It changes nothing in the project: it reads the templates through articy's editing interface without ever applying an edit. That interface has no way to cancel an edit, so this was tested on articy 4.4.1: after an export, every file of the project is byte for byte the same, and articy asks for no save.

## Import

Import previews what the file would change in this project, one row per item, each with a checkbox, and applies the ticked ones. It writes a log beside the file.

The import only ever adds. Nothing is deleted, renamed or overwritten, and what it adds depends on what the target already has:

| In the file | What the import does |
| --- | --- |
| A feature or template the target does not have | Creates it |
| A feature the target already has | Adds the properties it is missing |
| A template the target already has | Adds the features it is missing |
| A global variable the target does not have | Creates it, and its variable set if the target has none of that name |
| A global variable the target has with a different type | Leaves it as it is, and reports it as a conflict |
| A template the target has for a different object type | Leaves it as it is, and says so |
| A property definition | Not created yet: a property that uses one is created as an ordinary property, and the preview says which |

### Localization settings

The import also carries each property's localization settings: whether a built-in text property, per object type, and each feature property is localized and has voice-over. A row that would turn a setting off starts unticked, because that can discard translations or recordings the project already holds.

### Languages

The import never adds or changes a project's languages. articy's interface cannot change the culture of an existing language, and adding the source's main language first would leave no way to turn an existing one into it afterwards.

What the preview does instead is check whether the target's main-language text is really written in the source's main language, Greek text filed under English for instance, from a sample of its dialogue. When it is, the preview advises relabelling the language in articy's Localization view: click the wrench on the language and pick the right one under **Predefined**. Relabelling keeps all of the text.

## Build from source

Building needs Windows, the .NET 8 SDK and articy:draft X. The project references the `Articy.MDK` NuGet package, version 2.4.1, which matches articy 4.4.1.

```bash
dotnet build -c Release
```

The build lands in `bin/Release/`. A `.mdk` is a plain zip of that folder's files, and packaged builds go in `releases/`.

### Maintainer commands

Two more commands are hidden unless the environment variable `FIRECREST_ARTICY_DEV` is set to `1` or `true` for the user running articy, and neither changes the project:

| Command | What it does |
| --- | --- |
| Dump Template Design (read only) | Writes every object under Template Design and Global Variables, with all of its raw properties, to a text file |
| Self-Test (read only) | Exports the project, writes the file and reads it back, then plans an import of it into the same project. It passes when the file survives the round trip unchanged and every item plans as already matching |

## License

MIT, see [LICENSE](./LICENSE).
