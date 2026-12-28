# CI

`.github/workflows/build.yml` runs on pushes and pull requests to `main`, on `v*` tags and by hand.

- **Windows installer**: `build_all.bat clean` with .NET 10 and Inno Setup 6. The installer is kept as the `windows-installer` artifact.
- **Android**: compiles the Android project. A signed APK is built only when the secrets below are set.
- **Draft release**: on a `v*` tag, creates a draft release with the files attached. Publishing is manual. Notes come from `release-notes/<tag>.md` when present.

## Turning on the APK

Add these under Settings, Secrets and variables, Actions:

| Secret | Value |
| --- | --- |
| `ANDROID_KEYSTORE_BASE64` | The keystore that signed the earlier APKs, base64 encoded. If you never chose one, it is `%LOCALAPPDATA%\Xamarin\Mono for Android\debug.keystore` on the PC that built them. |
| `ANDROID_KEY_ALIAS` | Key alias (`androiddebugkey` for the debug keystore). |
| `ANDROID_KEYSTORE_PASSWORD` | Keystore password (`android` for the debug keystore). |
| `ANDROID_KEY_PASSWORD` | Key password (`android` for the debug keystore). |
| `FMOD_ANDROID_URL` | A private direct-download link to the FMOD Engine Android archive, version 2.03.14. FMOD does not allow redistributing it, so do not put it in this repository or in a public release. |

PowerShell, to get the base64 value onto the clipboard:

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes("$env:LOCALAPPDATA\Xamarin\Mono for Android\debug.keystore")) | Set-Clipboard
```

Then run the workflow again. A new keystore would stop the APK from updating existing installs.
