# Student app releases

The releases of the SEN-GEN student app (Android). The server reads this folder to show the download page
(`/get-app`) and to tell installed apps about updates.

| File | What it is |
|---|---|
| `SEN-GEN-Student-<version>.apk` | The app itself, one file per release. Not kept in Git because of its size |
| `releases.json` | The list of releases: version, date, notes, file size and checksum. Written by the release script |
| `signing-certificate.txt` | The fingerprint of the signing key, so a release made with the wrong key is stopped |

## Make a release

From the project folder:

```powershell
.\student-app\release.ps1 -Version 1.0.1 -Notes "What changed", "Another change"
```

Then publish the site as usual (see [deploy/README.md](../deploy/README.md)). Students get it the next time they
open the app.

- Add `-Required` when students must not keep using the old version.
- **Keep the newest APK here.** Every publish copies this folder to the live site. Older APKs can be deleted; their
  notes stay in the list.
- To withdraw a release, delete its APK here **and on the live site**, because publishing never deletes files
  there. Phones that already have it keep it, so follow up with a newer, fixed version.
- Don't rename files or edit `releases.json` by hand, except to fix the wording of `notes`.

## Keep the signing key safe

The first release makes a signing key in `%USERPROFILE%\.sengen\student-app-key`, outside this project. **Back up
that whole folder** somewhere private, and never commit or share it. Android only accepts an update signed with the
same key: if it is lost, every student must uninstall the app and install it again.
