# Prompter Scroller

Prompter Scroller is a Windows desktop app for presenting tall prompt images and formatted teleprompter text. Choose an image, set the scroll speed, and open it in a separate presentation window that can be moved to another display. Save text prompts as `.prompter` files and reopen them later to continue editing.

## Requirements

- Windows
- .NET 10 SDK

## Run

```powershell
dotnet run --project src\PrompterScroller.App\PrompterScroller.App.csproj
```

In VS Code, open **Run and Debug**, select **Prompter Scroller**, and press **F5**. The launch configuration builds the app before starting it. Install the Microsoft C# extension (or C# Dev Kit) if VS Code prompts you to configure .NET debugging.

Use **Add images** to add one or more JPG, PNG, GIF, BMP, or TIFF files to the playlist. Select an image in the playlist to preview it, adjust the scroll speed using the slider or by typing a value from 10 to 600 px/sec (default: 365), and choose **Start presenting**. The presentation opens paused; press an arrow key to start scrolling.

## Releases and updates

Stable Windows releases are built and published to this public GitHub repository by the workflow in `.github/workflows/release.yml`. To publish a version, push a semantic-version tag such as `v1.0.0`:

```powershell
git tag v1.0.0
git push origin v1.0.0
```

The workflow publishes a Velopack installer to GitHub Releases. Users should install the generated `PrompterScroller-win-Setup.exe`; installed copies check for stable releases at startup and ask before downloading and installing an update. Debug runs and copies launched directly from the build folder skip update checks. GitHub Releases must remain publicly accessible for the built-in updater to work without embedding a private access token. The free build is unsigned, so Windows may show a SmartScreen warning during installation.

Keyboard shortcuts (also listed on the main setup screen):

- **Up / Down** toggle playback on each press. The first press plays; the next pauses. Hold an arrow key to scroll manually.
- **F** toggles fullscreen.
- **+ / -** increase or decrease the scroll speed.
- **Home** returns to the top and resumes scrolling.
- **F11** also toggles fullscreen.
- **Esc** closes the presentation.

Move the presentation window to a second display before enabling fullscreen if you want to use an external monitor.

## Solution layout

- `src/PrompterScroller.App` — WPF presentation and image-selection UI.
- `src/PrompterScroller.Core` — session validation and business logic.
- `tests/PrompterScroller.Tests` — unit tests for session validation.

## Build and test

```powershell
dotnet build Prompter-Scroller.slnx
dotnet test tests\PrompterScroller.Tests\PrompterScroller.Tests.csproj
```
