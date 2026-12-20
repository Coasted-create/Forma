# Publishing a Dalamud update

1. Increase the plugin assembly version and matching manifest version. Build and test the release in its own project.
2. From the Forma checkout, run `./scripts/Package.ps1 -Project .` or `./scripts/Package.ps1 -Project ../FormaCloset` in PowerShell 7.2 or newer. Keep the project directory name identical to its internal name.
3. Create a GitHub release in the corresponding repository with a numeric tag such as `v2.3.3` for assembly `2.3.3.0`. Use all four components when the revision is nonzero. Attach `artifacts/dalamud/Forma.zip` or `artifacts/dalamud/FormaCloset.zip`. Publish it as the latest regular release when ready for the shared feed. Use prereleases for builds that should stay off the feed.
4. The Forma workflow runs on a Forma release and checks both repositories every six hours. For an immediate refresh after a Forma Closet release, select **Actions → Update Dalamud feed → Run workflow** in Forma. Check that the run succeeded and the public index shows the expected version.

The workflow reads public downloads and only commits `repo.json`. It validates package contents, GitHub asset hashes, assembly identities, API level and versions before replacing the index. It refuses downgrades. Never replace a published ZIP in place. Publish a higher version for corrections.

To check releases locally run `./scripts/Update-Repo.ps1 -Output ./artifacts/preview.json`. To test unpublished packages, add `-LocalRoot ..` with both projects side by side. Local preview timestamps come from the package files.
