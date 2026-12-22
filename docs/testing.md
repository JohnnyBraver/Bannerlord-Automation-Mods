# Testing

From this checkout, the parent environment builds and tests in Release with
restore enabled. Use `-NoRestore` after the first run. Tests run one project
at a time with one MSBuild node, no node reuse and no shared compiler.
Temporary files go under `.tmp/dotnet-temp`. Use `-TestProject` to limit
the projects searched by an xUnit filter.

```powershell
../scripts/build.ps1 -Repository .
../scripts/test.ps1 -Repository .
../scripts/test.ps1 -Repository . -TestProject PartyManager -Filter Recruitment
../scripts/build.ps1 -Repository . -Mods EquipmentManager
../scripts/deploy.ps1 -Repository . -Mods PartyManager -WhatIf
```

Only deployment installs files. Preview it in PowerShell 7.3+ and omit
`-WhatIf` to install the selected modules and required local dependencies.

For standalone builds, keep Bannerlord-Troop-Classifier beside this checkout
and set `$env:BannerlordGameRoot` to the installation directory. Override
`BannerlordGameBin`, `BannerlordModulesRoot`, `BannerlordWorkshopRoot`,
`UIExtenderExPath` or `MCMv5Path` for custom layouts.

```powershell
dotnet build BannerlordMods.sln -c Release -m:1 -nr:false -p:UseSharedCompilation=false
dotnet test tests/EquipmentManager.Tests/EquipmentManager.Tests.csproj -c Release -m:1 -nr:false -p:UseSharedCompilation=false
```

## Release tooling

From this repository, run the [environment scripts](https://github.com/JohnnyBraver/Bannerlord-Dev-Environment#check-tag-and-package-a-module)
in PowerShell 7.3+. Packaging builds directly from source with deployment disabled.
Omit `-Mods` to package all six modules. Use `-OutputDirectory` to preview ZIPs outside publish/.

```powershell
../scripts/check-version-bump.ps1 -Repository . -BaseRef origin/main
../scripts/package.ps1 -Repository . -Mods SettlementAutomationCore -OutputDirectory ../.tmp/packages
```
