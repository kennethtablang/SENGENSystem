# SEN-GEN student app

The Android app for students. It opens the SEN-GEN site in its own window and adds what a browser tab can't do well
on a phone:

- **Students only.** The server refuses faculty and staff accounts that sign in through the app.
- **Automatic updates.** Each time it opens (at most hourly), it asks the server for a newer release, downloads it,
  checks it, and offers to install it. Android asks the student to allow this once.
- **Photos.** Journal photos can be taken with the camera and are made small enough to upload.
- **Downloads.** DTR, resume and other PDFs are saved to `Downloads/SEN-GEN` and opened.
- **No connection.** A clear message with **Try again** instead of a browser error.

It needs Android 10 or newer. iPhones and older phones can use SEN-GEN in the browser.

## App release or site publish?

The pages come from the site, so changes to the client or server reach the app as soon as the site is published.
Make a new **app release** only when something in this folder changes.

## Make a release

See [app-releases/README.md](../app-releases/README.md). You need Visual Studio's **.NET MAUI** (Android) workload.

## Change the site address

The address is `ServerUrl` in `SENGEN.StudentApp.csproj`. When the school's own domain is ready:

1. Make sure the new address works, and keep the old one working.
2. Change `ServerUrl` and make a release with `-Required`.
3. Publish. Installed apps fetch the update from the old address, then use the new one. Students sign in again.
4. Retire the old address only after students have updated.

## Try it against this computer

Build with a plain `http` address. `10.0.2.2` is this computer as the Android emulator sees it:

```powershell
dotnet build student-app -p:RuntimeIdentifiers=android-x64 -p:ServerUrl=http://10.0.2.2:5401
```

`release.ps1` refuses `http` addresses, so a test build can't be released by mistake.

## What is where

| File | Purpose |
|---|---|
| `MainActivity.cs` | The window: web view, camera and file picker, Back button, no-connection screen |
| `Updater.cs` | Finds, checks and installs new releases |
| `PageFiles.cs`, `PrivateFiles.cs` | Saving and opening files the pages produce |
| `InstallAnswer.cs` | Private receiver for Android's answer about an update. Keep it unexported: the answer can open a screen |
| `Photos.cs` | Shrinks photos just taken |
| `Java/…/WebBridge.java` | What the pages see as `window.SenGenApp` (used by `shell/studentApp.js` in the client) |
