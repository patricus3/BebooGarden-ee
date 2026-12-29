# CI

`.github/workflows/build.yml` runs on pushes and pull requests to `main`, on `v*` tags and by hand.

- **Windows installer**: `build_all.bat clean` with .NET 11 and Inno Setup 6. The installer is kept as the `windows-installer` artifact.
- **Android**: builds on .NET 11 (CoreCLR), checks that the APK contains OpenAL Soft for arm64-v8a and x86_64, and keeps a release-signed APK only when the secrets below are set. No separate audio SDK is needed.
- **Draft release**: on a `v*` tag, creates a draft release with the files attached. Publishing is manual. Notes come from `release-notes/<tag>.md` when present.

## Turning on the APK

Add these under Settings, Secrets and variables, Actions:

| Secret | Value |
| --- | --- |
| `ANDROID_KEYSTORE_BASE64` | The keystore that signed the earlier APKs, base64 encoded. If you never chose one, it is `%LOCALAPPDATA%\Xamarin\Mono for Android\debug.keystore` on the PC that built them. |
| `ANDROID_KEY_ALIAS` | Key alias (`androiddebugkey` for the debug keystore). |
| `ANDROID_KEYSTORE_PASSWORD` | Keystore password (`android` for the debug keystore). `ANDROID_STORE_PASSWORD` is accepted too. |
| `ANDROID_KEY_PASSWORD` | Key password (`android` for the debug keystore). |

PowerShell, to get the base64 value onto the clipboard:

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes("$env:LOCALAPPDATA\Xamarin\Mono for Android\debug.keystore")) | Set-Clipboard
```

Then run the workflow again. A new keystore would stop the APK from updating existing installs.

## Local audio smoke test

On Linux, from the repository root after `git lfs pull`:

```sh
ALSOFT_DRIVERS=null dotnet run --project tools/AudioSmoke -c Release -- BebooGarden/Content --all
```

On Windows, set `$env:ALSOFT_DRIVERS = "null"` and run the same `dotnet` command. This checks the mixer and decoders, not what the audio sounds like on real hardware.
