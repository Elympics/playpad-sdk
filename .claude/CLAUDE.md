# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Shared memory

Use `.claude/MEMORY.md` as your memory for this package, instead of your local/auto memory. Append important findings there, following the format rules at its top (including regenerating `MEMORY.short.md`). The short version is imported below. Open `MEMORY.md` for details before acting on an entry.

@MEMORY.short.md

## What this is

`com.daftmobile.elympics-playpad` is the Elympics PlayPad SDK, a UPM package that depends on the Elympics SDK (`com.daftmobile.elympics`, version pinned in `package.json`). It's developed on GitLab (`elympics/sdk/playpad-sdk`) and mirrored to GitHub as `Elympics/playpad-sdk`.

- CI tests the package against the Elympics SDK repository's default branch (`CI_ELYMPICS_SDK_GIT_PATH_OVERRIDE`), not against the pinned version.
- `Runtime/Plugins/MessagePackGenerated.cs` comes from `.scripts/generate_message_pack.sh`. Re-run it whenever a lobby or Rooms `[MessagePackObject]` type changes, because CI (`verify-messagepack-generated`) regenerates the file and fails on any difference.

## Editor CLI commands

`Editor/UnityCli/` is the `ElympicsPlayPad.Editor.UnityCli` assembly: `[CliCommand]`s for `com.unity.pipeline` (optional, not a package dependency: the assembly, and the CLI tests behind `#if ELYMPICS_UNITY_PIPELINE`, compile only with pipeline 1.0 or newer), built on the SDK's `Elympics.Editor.UnityCli` helpers (`CliRun`, `CliArgs`).

- Commands are `<verb>_<noun>` in the `playpad` group (`[CliCommand(PlayPadCliNames.Group, ...)]`, run as `unity command playpad <verb>_<noun>`), and their methods are named verb-first too:
  - `playpad get_template_status`, `playpad install_template`, `playpad get_template_values`, `playpad set_template_values` (WebGL template, `PlayPadTemplateCliCommands`).
- `PlayPadDeprecatedCliAliases` keeps the old global names (`playpad_install_template`) working; name only the grouped form in messages and docs.
- The template's `TEMPLATE_*` environment variables and `ELYMPICS_*` custom values are defined once, in `PlayPadPreProcessBuild.TemplateValues`.
- Tests (`Tests/Editor/`, category `UnityCli`) check the error code and the "Fix:" hint with `PlayPadCliAssert.HasCodeAndFix`.

## Releasing

See `.claude/RELEASING.md`.
