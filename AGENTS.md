# Repository guidance

## Layout

Desktop WinForms apps live in `src/*Icon`, with shared source in `src/TrayIconLibrary`. `src/UWP_*` contains separate Store packaging projects.

## Build

Use Visual Studio MSBuild, not `dotnet build`, because the projects resolve COM references. Build individual desktop projects rather than the whole solution, which also requires Store packaging tools.

The apps target .NET Framework 4.8, except MicIcon (4.7.2). Install the corresponding targeting packs.

From the repository root, for example:

```powershell
MSBuild .\src\CpuIcon\CpuIcon.csproj /p:Configuration=Release /p:Platform=AnyCPU
```

For MicIcon, first restore its dependencies with NuGet CLI:

```powershell
nuget restore .\src\MicIcon\packages.config -PackagesDirectory .\src\packages
```

Outputs go to `bin/Release` or `bin/Debug`. Ask before starting microphone capture or stopping installed icons.

## Packaging and releases

- Run `build_portable.bat` and `build_setup.bat` **from the `setup` directory**. They require 7-Zip and Inno Setup 6 at the paths specified in those scripts; packages go to `bin/Release`.
- Release packages contain six apps, excluding MicIcon.
- For a version bump, update `AssemblyVersion` and `AssemblyFileVersion` in **every app's** `Properties/AssemblyInfo.cs`, plus `MyAppVersion` in `setup/config.iss`.
- `.github/workflows/release.yml` builds `vX.Y.Z` tags and creates draft releases. Publication is manual.
