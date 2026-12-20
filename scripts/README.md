# Publishing a Dalamud update

1. Increase the plugin assembly version and matching manifest version. Build and test the release in its own project.
2. From the Forma checkout, run `./scripts/Package.ps1 -Project .` or `./scripts/Package.ps1 -Project ../FormaCloset` in PowerShell 7.2 or newer. Keep the project directory name identical to its internal name.
3. Create a GitHub release in the corresponding repository with a numeric tag such as `v2.3.3` for assembly `2.3.3.0`. Use all four components when the revision is nonzero. Attach `artifacts/dalamud/Forma.zip` or `artifacts/dalamud/FormaCloset.zip`. Publish it as the latest regular release when ready for the shared feed. Use prereleases for builds that should stay off the feed.
4. The [FormaPlugins distribution](https://github.com/Coasted-create/FormaPlugins) checks both projects for public releases every six hours. For an immediate refresh, select **Actions → Update Dalamud feed → Run workflow** there. Check the public index after the run. The older index in Forma is a secondary feed.

The distribution workflow reads public downloads and commits versioned packages with the index. It validates package contents, GitHub asset hashes, assembly identities, API level and versions before replacing the index. It refuses downgrades. Never replace a published ZIP in place. Publish a higher version for corrections.

For private sources, keep the three checkouts side by side. Prepare both packages and run `./scripts/Stage-Distribution.ps1`. Review the changes in FormaPlugins. Commit the new ZIPs and `repo.json` together and push to its main branch. Private releases are invisible to the public workflow.

To check releases locally run `./scripts/Update-Repo.ps1 -Output ./artifacts/preview.json`. To test unpublished packages, add `-LocalRoot ..` with both projects side by side. Local preview timestamps come from the package files.
