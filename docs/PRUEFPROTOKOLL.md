# Test report · Forma 3.7.1.1

The native ImGui tests compare the disabled state, item flags, opacity and style stacks before and after each main window draw. They click the adaptive face button on a locked layer and while mesh data is missing, then upgrade and recalibrate a simulated face. An independent window must still accept clicks after each edit. These tests run outside the game.

The bridge regression test launches PowerShell using the wizard-generated Codex configuration and the scripts embedded in the DLL. It redirects the client to a unique test pipe. The editor runs against a simulated actor and an in-memory scaling provider. It checks version reporting, schema discovery, Shiba preset validation, the reported tip turns, attachment protection, per-joint limits, stale revisions, preview delivery and undo. The separate MCP protocol suite checks invalid fields, ranges, validation routing and older plugin detection. See `validation.json` in the archive for the run associated with each binary.

The attachment tests exercise a legacy layer with a translated and rotated root, an existing profile, partial strength, layer reordering, a hidden layer and a curl on the same layer. They also check a tail already shortened with older controls, including rejection of excessive cumulative scaling and restoration after undo.

The [in-game checklist](IN_GAME_TEST.md) covers the separate live and visual tests. Running the isolated suite leaves the player's session untouched.

## Historical results for 3.6.0

## December 21, 2026

The isolated test run covers own-copy GPose identity and teardown, rays at three fields of view, face materials and expression copies, profile and body landmarks, linked movement bounds, bilingual design requests, negative prompts, collection history and import validation. The wardrobe tests check separate fit permission, ownership, restoration after lease expiry, one-use inspection results and the unchanged saved character. The paired client uses the production plugin assemblies, local pipes and simulated game services.

See `validation.json` in the development archive for the binary hash and the checks enabled on that build. The [in-game checklist](IN_GAME_TEST.md) is still open. Simulated actor identity, cameras and redraws cannot establish behavior inside FFXIV. Studio shading and reference marks require visual review on your model.

## Historical results for 2.9.0

**December 20, 2026** · Isolated release build for Windows x64, .NET SDK 10.0.401, Dalamud 15.0.4.3 with API 15, Customize+ 2.2.1.3 and game build `2026.11.25.0000.0000`. The following results describe that earlier release. Each build generates `validation.json` with the tested assembly hash and the checks enabled for that run.

## Results

**2.4–2.9.** The offline run includes native ImGui input, local face landmarks and correction, reference scores, texture loading and fallback, lighting and poses, saved design briefs, relative edits, brush isolation, custom bone selections, skeleton analysis and preset conversion on copies. Landmark tests use synthetic inputs. Real accuracy depends on framing, expression, hair, lighting and face shape. The score compares marked proportions.

**Paired styling.** A separate integration run builds both plugins from sibling checkouts. It exercises shape revision checks, temporary overlays, cancellation, Keep, rollback, undo, permission changes and camera tickets. The test uses simulated game services, a synthetic image and the real local MCP transport. The wardrobe and Customize+ profiles stay outside the test.

**Reference input.** Automated tests use synthetic images and simulate clipboard, textures and file drops in an ImGui test window. File selection coverage begins when the path is received. The actual clipboard stays untouched. Explorer and FFXIV interaction still require in-game checks.

**Body Studio.** The archive test combines a Miqo’te head and both connectors with equipment for the female Hyur model. It measures collar height before and after fitting and compares front, side and back pixels with and without the simplified body in slot 15. Tests use the rest pose. Actual character equipment and animations require in-game checks.

**Editor and history.** Checks cover refining authorized layers, variants, mirroring, protected regions, facial limits and undo. Camera tests simulate fixed portrait angles, detail crops and lens reuse. Body Studio renders test geometry with a depth buffer. ImGui tests simulate delivery of the finished texture. Two test textures cover reference display and measurement input. Shape review uses synthetic cross-sections and eyelid movements. Library tests reload partial presets and version history from a temporary directory.

**AI Assistant.** Tests cover separate projects for Codex, Claude Code and Claude Desktop, preservation of modified files, embedded scripts and local status. A separate process tests MCP using both real scripts and a simulated editor. Checks include preview, stale revision rejection, undo, image-only access and receipt of an image block. See `mcpProtocolChecks` in `validation.json` for protocol results.

Testing with a signed-in assistant on this build, Claude Desktop setup and a second PC remains pending.

Camera tests use a local camera structure and simulated viewing directions. They cover all eight angles in both rotation directions, cancellation, restoration, camera replacement and session permissions. Cammy tests use a test provider for the public `Enabled` property and a simulated command service. The separate `tests/AngleViews.ps1 -Slow` test uses randomly named temporary connections. Visual inspection of real camera movement requires an in-game test.

**Quick setup and C+ templates.** Tests intercept launch requests and check the path, starter prompt and fallback. Claude Desktop tests use only temporary settings. Direct import checks cover types in the installed Customize+ DLL, its template loader and copy constructor. A test service simulates registration. No existing profile was written.

**Pending [in-game validation](IN_GAME_TEST.md) for 2.9.0.** Check app launch, connection from local chat and persistence of a new C+ template. For fixed body angles, test framing from too far away and too close, camera restoration and drag cancellation.

Image tests simulate projected face and body points and texture and JPEG services. A separate pipe test sends a synthetic maximum-size response through the PowerShell client. Actual character capture and visual quality remain unverified.

| Subject | Observation |
|---|---|
| Compilation | Full release rebuild of both projects with 0 errors and 0 warnings |
| Automated run | 3,815 checks, 43 additional MCP checks and 33 separate camera client cases with synthetic replies. See `validation.json` for check count and assembly SHA-256. |
| Rest pose geometry | 4,276 of 4,276 targeted rays hit surfaces with normalized weights |
| Simulated movement | 7,632 of 7,632 nearest hit positions matched an independent reference, including 687 occlusions |
| Model sample | 18 face types by race and sex, 12 equipment models from the game archive and 24 local mod files |
| Facial regions | 12,256 of 12,256 hits across 112 game archive faces and 325 distinct local mod files. For 6,128 rays a synthetic head-bound surface covered the skin. |
| Interface | Six modes and ten panels in German and English at 460 × 390, 550 × 780 and 720 × 850, plus two startup states |
| Feature contours | 12,256 of 12,256 visible masks had transparent edges. Repeat hits within a feature matched in position, grid and opacity. |
| Brush gradients | 12,256 of 12,256 locally computed gradients had visible centers, transparent edges and bounded brightness differences between adjacent samples |
| In-game validation | Pending. The development plugin is tested in a separate directory before updating the existing development path. Automated checks do not operate the game. |

Additional `--pipe` tests use random private Windows pipes and a simulated skeleton. They exercise the bundled PowerShell client for control queries, mixed previews, status and undo. They also cover invalid requests, timeouts, connection changes, masks, intervening manual edits and starting profile protection. The test client communicates only with the simulated session.

Counts refer to individual assertions. Many include multiple measurements or inputs. They do not measure real game sessions.

## Face selection coverage

- **Feature contours.** Separate upper lip submodels produce one area. Upper and lower lids occlude the iris at the edges. Other cases include hidden controls, moving skin, rigid faces and the nose tip. ImGui produces the same area as the pointer moves within a feature. Eyes remain selectable at zero opacity.
- **Brush gradients.** Tests compare the same weighted surface with different diagonals, subdivisions and overlapping geometry. Other cases cover narrow areas, coarse surfaces, missing projection data and brush hardness.
- **Historical oblique reference.** A separate comparison from a previous build hit 22,150 of 22,150 targets across 325 distinct local face files at 0°, 15°, 30°, 45° and 60°. Paired controls used the nearer side. The sample includes available control names from the newer list. Count these separately from frontal tests.
- **Fine adjustment and camera.** Tests distinguish upper and lower lips and lids, protected neighbors, iris and nose regions. At 5× zoom, five pixels of simulated depth movement correspond to one millimeter. A synthetic camera tests framing, saved perspectives and restoration. Face Studio uses a curved test surface and real ImGui input for selection, zoom, light and background.
- Tests derive skin points from each file's active geometry. Targets include iris, brows, nose bridge, both sides of the nose, cheeks, upper and lower lips and jaw. Each of 427 newer skeleton files uses 14 points. Ten older faces use 15 each with their own eye and lid bones. Standard picking and **Whole face** must both return the expected group. Paired targets also check side, and lips check upper or lower.
- Each measurement runs once without extra geometry and once with a large quad rigidly attached to `j_kao` in front of the face. In the second pass the nearest geometric hit must always be **Head** while the editable target must remain the correct feature. Separate tests cover occluding hands, rear hits, stacked surfaces in one mesh, rotation, scaling, zoom and absence of large color patches.
- ImGui tests with a synthetic skeleton click the anatomy map and drag the nose, both eyes, cheeks and mouth corners with 3% neighbor influence. Checks cover target, affected bones, undo, mirroring, wheel input, manual hit selection and unchanged simulated base profile values. Save and reload tests verify filter persistence.
- A separate offline comparison from a previous build mapped 11 approximate positions from each of two screenshots onto six sample shapes with two hairstyles each. With eye-only alignment, the estimated chin landed on the lower lip in 16 of 24 runs. Adding mouth height alignment produced 264 of 264 correct group assignments. This approximates different proportions. The actual mod combination and game camera remain unverified.

## Tests performed

**Sources and Customize+ contract.** Local Sculpt+ release and development builds and installed libraries were compared against corresponding source revisions. Tests load the real CustomizePlus DLL in an isolated .NET load context and inspect seven IPC signatures and internal members for read-only conflict detection. Real converters for template format 7, profile data objects and re-export process synthetic shapes including single-axis changes and child transforms. Constructed examples cover formats 4–6. No running Customize+ instance participated.

**Session and protection.** The real Forma constructor ran with mock services. Checks covered registration and disposal of commands, events and IPC, version gates, third-party temporary previews, an open template editor, changed base data, unknown return codes, missing IDs, cleanup retries, character changes, A/B and emergency reset. Display and removal IPC calls were simulated. One test covers reset before the first framework update.

**Input and layout.** Local Dalamud bindings and `cimgui.dll` create an independent ImGui context. Mouse and keyboard events select modes, regions, layers and sliders. A synthetic weighted mesh exercises window logic through the simulated IPC call. Screenshots come from ImGui draw lists using system fonts and a local icon font. The browser report shows 152 views including 54 for setup of the three apps.

**Model processing.** Lumina reads original data directly from SqPack. Additional files come from local mod storage. Alongside individual checks, model groups went through production preprocessing. For four artificial poses per model, block-based picking was compared with a separate calculation over all triangles. Allowed position error was 0.00001 model units. These checks cover the algorithm. Actual character rest pose, mods, transparency, game camera and projection may differ.

**Client structures.** Synthetic data using real FFXIVClientStructs types covered two partial skeletons, face attachment, orientation, parent relationships, additional bones, invalid rotations and cyclic parents. A synthetic camera tested focus, zoom, seven restored values and camera object changes. Tests neither read nor changed game process memory.

**Editing and data.** Checks included 5,000 rotations with critical angles, symmetry, multi-selection, per-side sliders, all 66 sliders on a reference skeleton, masks, smoothing, layer order and locks. Storage tests in temporary folders covered truncated files, backup recovery, version limits and rejection of unknown newer data. A second read before shutdown simulated recovery after interruption.

**Update scope.** Tests write to dedicated temporary directories. The update covers only Forma program files at the existing development path. The ZIP excludes third-party DLLs, original models and profiles.

## Reproduce from source

Open PowerShell 7.2 or newer in the extracted source directory. Basic checks require local Dalamud references. UI tests also require `cimgui.dll`, Windows Segoe UI fonts and `FontAwesomeFreeSolid.otf` from local Dalamud resources.

```powershell
./Build.ps1 -Screens -Package
```

The extended run requires the exact Customize+ folder, game archives and optionally custom MDL paths. Set `FFXIV_GAME_DIR` to the game directory containing `sqpack`. The example uses separate absolute path lists for general geometry and face models ending in `_fac.mdl`. Face tests count identical file contents once.

```powershell
$cp = Join-Path $env:APPDATA 'XIVLauncher\installedPlugins\CustomizePlus\2.2.1.3'
$sqpack = Join-Path $env:FFXIV_GAME_DIR 'sqpack'
$models = Get-Content -LiteralPath 'C:\path\to\models.txt'
./Build.ps1 -CustomizePlus $cp -Sqpack $sqpack -Models $models -FaceList 'C:\path\to\faces.txt' -Pipe -Screens -Package
```

The exact model list stays local to keep private mod paths out of the source package. Different inputs or omitted options change the check count. Individual results appear in `artifacts/build.log` and `artifacts/tests.log`. The `-Package` option reopens ZIP entries and compares them with their inputs. See `artifacts/SHA256SUMS.txt` for checksums of both archives and the shipped DLL.

For the optional browser test, run `node tests/ReportSmoke.cjs` after `-Screens` with `playwright-core` and Edge or Chrome available. Run `./tests/AngleViews.ps1 -Slow` for the separate synthetic camera cases. To test the combined connection, see [Forma Closet testing](https://github.com/Coasted-create/FormaCloset/blob/main/docs/TESTING.md).

## Outstanding checks

An actual game capture and extended session with the user's character remain pending. Priorities include interaction with the loaded Customize+ instance, individual sliders and masks, mouse input reaching the game camera, animation freeze and release, head view, preview images, equipment and zone changes and state after unloading. See the [acceptance checklist](IN_GAME_TEST.md) for expected results.
