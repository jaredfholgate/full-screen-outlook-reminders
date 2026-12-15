# Contributing

Issues and pull requests are welcome. For bugs, see [SUPPORT.md](SUPPORT.md);
for larger changes, consider opening an issue first to discuss the approach.
Participation is subject to the [code of conduct](CODE_OF_CONDUCT.md).
Please report vulnerabilities privately as described in [SECURITY.md](SECURITY.md).

## Develop

The application targets Windows 10 and 11. Install the .NET 10 SDK and the
[Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).
Then, from the repository root:

```powershell
dotnet restore IntoFocus.slnx
dotnet run --project src\FullScreenOutlookReminders\IntoFocus.csproj
```

For a reminder preview without Outlook sign-in or startup registration:

```powershell
dotnet run --project src\FullScreenOutlookReminders\IntoFocus.csproj -- --demo --demo-seconds=60
```

## Submit a change

1. Create a branch and make a focused change. Add or update tests and documentation where appropriate.
1. Run the relevant tests. The Build workflow runs these on Windows:

   ```powershell
   dotnet restore IntoFocus.slnx
   dotnet test IntoFocus.slnx -c Release --no-restore
   .\tools\Install-IntoFocus.ps1 -SelfTest
   ```

1. Open a pull request describing the change and how you checked it.

See the [design and development notes](docs/design.md) for architecture, build,
and release details. Contributions are licensed under the [MIT License](LICENSE);
retain applicable third-party notices.
