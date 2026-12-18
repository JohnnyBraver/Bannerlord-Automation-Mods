---
name: bannerlord-versioning
description: Choose or review release versions, minimum Core dependencies and changelogs for Bannerlord Automation Mods. Use when planning a release, deciding patch versus minor, or updating module versions. Skip routine builds and installs that do not change versions.
---

# Bannerlord mod versioning

Apply this repository's compatibility policy while modules are on 0.x. Version each module independently. Respect explicit version choices and flag concrete conflicts such as a version already published or a required API missing from the proposed minimum.

## Establish the baseline

- Check `git status -sb`, the module's `publish/<Module>_CHANGELOG.md`, project file and `SubModule.xml`. Find the last published tag with `git tag --list '<Module>-v*' --sort=-version:refname`. Older releases may have shared tags. Reconcile conflicting evidence with the user's release history.
- Compare against that release using `git diff <tag> -- <Module>`. Include untracked source and relevant shared changes. A local installation, branch name, ZIP or draft version alone does not establish publication.
- Fold further work into the pending release. Reclassify the whole unreleased change set if its impact grew. Never increment once per commit or reuse a published version.

## Decide by impact

| Change since publication | Default for 0.x |
| --- | --- |
| Fix, performance work or internal refactor preserving intended behavior | Patch |
| Core adds optional provider interfaces, callbacks or queries while old clients still work | Core patch |
| Meaningful new player feature, changed strategy or substantial default behavior redesign | Minor for the affected module |
| Core removes or changes a required contract, forces clients to migrate, or introduces a major framework milestone | Core minor with migration notes |
| No distributed change to a module | No bump |

For a patch increment the final component. For a minor increment the middle component and reset the patch to zero. Revisit this convention before 1.0.

Check compatibility in both directions. Can a previously compiled provider still load and work against new Core? Can the new consumer run on old Core? Look for changed signatures, required interface members, constructor changes, execution order, defaults, save data and persisted MCM dropdown indices. Distinguish source review from verified runtime compatibility.

Set each consumer's minimum to the earliest Core release providing every required API and behavior. Leave unrelated consumers alone. A new dependency alone does not dictate a consumer minor bump.

For example, Core 0.7.1 adds optional transaction sequences while keeping the original analyzer interface. Trade Optimizer 0.8.0 needs Core 0.7.1 and changes trading strategy. A later optimizer-only threshold fix would be 0.8.1 with the same Core minimum.

## Record the decision

Give a compact comparison per module showing published version, proposed version, minimum Core and the decisive change. For a borderline call, state what would justify the other bump. Call out any unresolved compatibility risk. A review request alone does not authorize edits.

When applying a decision, align `Version`, `AssemblyVersion` and `FileVersion` in each project, the module's own XML version and applicable `DependedModule` entries. Update the pending changelog with requirements, player impact, settings migration and provider changes as applicable. Keep published entries intact. Keep local builds marked Unreleased until release.

Check the resulting diff for stale version references. When packaging or installing is requested, build Core before dependent mods and compare the deployed DLLs and manifests with the intended versions. Treat commits, tags and publication as separate actions.
