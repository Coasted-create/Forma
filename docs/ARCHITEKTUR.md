# Forma 3.6.0 · Architecture and scope

For Body Studio, the shared model loader skips the simplified full-body model in slot 15 before decoding and retains connectors in slots 13 and 14. The original equipment file determines the source skeleton and the wearer determines the target. A background worker fits shared equipment using bone weights and inheritance in `human.pbd`, using the Penumbra-resolved file when available. Picking and shape review use the same calculation. Hiding parts affects only the studio image.

## Fork origin

Forma derives from the installed release of [Sculpt+ 0.2.2](https://github.com/Coasted-create/SculptPlus/tree/c6d5782c3507ed1cf830ecb66349d6b2c251cd3c) by Coasted-create and contributors. The separate [development revision](https://github.com/Coasted-create/SculptPlus/tree/80edee76a48994bc0358971875bfe10b6b9e9d5e) was handled independently. Original project notes and text archives of earlier publishing workflows remain in `docs/upstream`. Publication is manual.

Forma has its own project, assembly, Dalamud identity, command, resources, settings, data folder and IPC channels. It uses .NET 10, x64, API 15 and the existing Dalamud libraries. [Customize+ 2.2.1.3](https://github.com/Aether-Tools/CustomizePlus/tree/ff7336169bb176e02b46374eccc136e74ae1c2c7) remains the scaling engine. See `LICENSE` and `NOTICE` for licensing and credits, including the bone table.

## Development status

| Phase | Development build features | Evidence |
|---|---|---|
| 0.1 | Separate identity, `/forma`, local character restriction, temporary preview and cleanup | Build, mock service registration, real DLL contracts and simulated previews |
| 0.2 | Separate environment, viewport, editing, document, storage and UI | Construction and disposal with mock services, ImGui windows |
| 0.3 | Surface picking, highlights, anatomical fallback, points and multi-selection | Model files, reference calculations and input tests |
| 0.4 | Handles, rings, axes, numeric inputs, extra bones, sliders and favorites | Transform and window tests |
| 0.5 | Brushes and custom tool combinations | Weights, masks, smoothing and input |
| 0.6 | Anatomical groups, neighbors, independent sides and natural limits | Reference skeleton and controlled poses |
| 0.7 | Layers, strength, order, history and recovery | Document and session tests |
| 0.8 | Per-character library, versions, gallery, metadata, sharing and A/B | Storage, Customize+ conversion and ImGui |
| 0.9 | Version gates, conflict detection, rate limits and runtime indicators | Failure cases, local model measurements and synthetic client structures |
| 1.0 | Private live editor with six modes | Offline checks complete. [In-game validation](IN_GAME_TEST.md) pending. |
| 1.0.1 | Facial features in Direct, Sculpt and Custom surface tools | Separate head and skin hits, anatomical filters and picking on game and mod models |
| 1.1.0 | Smooth highlighting, precise face picking, fine adjustment, camera controls and Face Studio | Local geometry, gradients, input, undo, light and camera state checks |
| 1.2.0 | Full feature highlights in Direct, non-brush Custom tools and Face Studio | Contours, occlusion, poses and stable shapes across control points |
| 1.3.0 | Local Codex previews, profile occlusion, precise labels and high-zoom input | Windows pipe, simulated IPC, undo, projection comparison and input |
| 1.4.0 | Individual game crops independent of editing permissions | Cropping, permission changes, transfer, expiry and cancellation |
| 1.5.0 | Cammy freecam and eight permission-based Forma views | Camera ownership, angles, restoration and cancellation |
| 1.5.1 | Automatic framing for fixed body views | Image size, pitch, distance, manual input and final frame checks |
| 1.5.2 | Rotation with direction and projection axis checks | 180° rotation, delayed projection and valid body crops |
| 1.6.0 | In-editor setup for Codex, Claude Code and Claude Desktop | Project files, local connection, MCP over stdio, simulated preview and image requests |
| 1.6.1 | Direct app selection, automatic connection test and new Customize+ templates from presets | Simulated launches, test configurations, UI input and installed Customize+ types |
| 1.7 | Refinement, variants and style | Per-layer session permission, atomic edits, masks, cumulative limits and undo |
| 1.8 | Portraits and detail views | Five angles, seven regions, controlled restoration and repeatable lens settings |
| 1.9 | Shape review | Pose-dependent widths, intersections, symmetry, expressions and layer contributions |
| 2.0 | Body Studio | Worker-thread depth buffer, three arm poses and independent lighting |
| 2.1 | References | Local image pair, normalized spans and bounded slider values |
| 2.2 | Surfaces and brushes | Anatomical isolation, connected areas, tangential pinch and spread, quaternion smoothing |
| 2.3 | Library | Partial presets, saved control selection, weighted layer blending, version images and A/B |
| 2.4 | Navigation | Labeled sections, compact selectors, guide, contextual help and a dedicated Reference section |
| 2.5 | Portrait matching | Local facial landmarks, pupil seeding, manual corrections and normalized span comparisons |
| 2.6 | Body Studio | UV sampling, diffuse decoding, lighting, backgrounds and seven pose choices |
| 2.7 | Designer | Named preferences, feedback, authorized relative refinements and in-memory comparisons |
| 2.8 | Sculpting | Focused bone groups, anatomical selection and smoother strokes |
| 2.9 | Compatibility | Skeleton diagnostics, model and skin hints, version-aware shape links and compatible copies |
| 3.0 | Own GPose copy | Index, address, name and world checks, session teardown and camera-independent surface rays |
| 3.1 | Face Studio | Local diffuse atlas, cutout-aware picking, independent expression previews |
| 3.2 | Front and side reference matching | Per-view landmarks, normalized spans, revision checks and individually protected features |
| 3.3 | Body Studio | Opacity sampling, material fallback, poses and lighting presets |
| 3.4 | Anatomical motion | Joint spacing, connected groups and paired bounds |
| 3.5 | Character Designer | Bilingual local keyword plans, negative constraints and three alternatives |
| 3.6 | Character Library | Collections, visual revisions and portable FORMA3 packages without photos |

Studio and inspection behavior is shared across modes. Studio poses affect only a skeleton copy. Shape review uses the live pose. A bounded test compares triangle edges across meshes. Cross-sections measure width by height in four projections. Arms and clothing can affect width. Measurements are advisory and trigger no automatic corrections.

## Optional wardrobe integration

The two plugins use a versioned string IPC endpoint, `Forma.Closet.v1`. Neither plugin references the other's assembly. The optional paired test runner references the two test projects in sibling checkouts. The production plugins only exchange bounded JSON.

- **Shapes.** Listing and wearing require the persistent wardrobe permission and a loaded character library. A preset link carries an ID, a revision and a display name. Feature-only presets stay out of the catalog. A linked preview belongs to one player and has an eight-second expiry. Closing Closet, changing characters or revoking access releases it. A missed heartbeat is handled on the next framework update.
- **Confirmation.** Closet checks the shape before the equipment transaction and confirms the wear choice after the equipment step succeeds. Forma checks the current rig again. If confirmation fails, Closet attempts to restore equipment. The operations span separate plugins and storage systems. A process crash can interrupt recovery. Check both sides after interruption.
- **Chat.** Views and numeric edits use the editor's existing permission session. Closet submits one request at a time. Forma services it on an eligible draw frame. Changing permissions discards queued work. The wardrobe revision and editor revision are independent. Canceling a view is restricted to its own ticket. Manual Studio pins use an in-memory path separate from assistant results.
- **Rendering.** Body Studio uses bounded material and texture reads from attached models. Decoding runs outside drawing. Texture support is approximate. Live camera captures are separate from synthetic Studio renders.

## Assistant and camera

The DLL embeds both PowerShell scripts. Setup creates app-specific workspaces and opens the selected chat or terminal on request. Only explicit Claude Desktop setup edits its configuration. Forma stores no credentials. The app launches a local MCP server exposing five fixed tools for the existing client. The endpoint remains `Forma.Codex.v1`. Permissions apply to all local programs under the same Windows account. The local `probe` is separate from app status and control requests.

`CharacterCrop.Frame` uses projected local character joints to frame up to 40% of the game window. `CharacterPicture` verifies actual texture size and encodes the same crop in memory with a maximum edge of 1,024 pixels and size of 180,000 bytes. `CharacterViews` allows one capture at a time and checks session, revision, window and crop at retrieval. Requests expire after five seconds, or nine with automatic rotation. Captures are at least two seconds apart.

Only authorized fixed angles for `-View Face` or `-View Body` allow camera movement. Framing stays manual with `Current` or active Cammy freecam. For fixed angles the character can initially be small or clipped. After rotation, `FocusCamera` measures projected height and position and temporarily adjusts field of view and pitch. If the widest field is insufficient, Forma increases distance within normal camera limits.

Capture requires three stable frames and a valid final crop. Dragging cancels movement. On completion or cancellation, Forma restores its changes if the same camera is still active and the user has not taken control. Manual zoom takes priority.

The [local chat connection](CHAT.md) lasts one session. `PreviewPipe` carries individual JSON lines. `ChatPreview` processes a request only while drawing the active editor. Revision checks include the entire layer state and current skeleton. `ApplyAssistant` validates the proposal on an independent copy. Only a fully valid draft enters normal history and preview.

Feature outlines account for occluding facial surfaces from other submodels. The shared budget is 24,000 triangles per highlight. On dense models, the selected area takes priority over extra occlusion. `RegionProjection` compares two reference points with Dalamud's projection and falls back to direct API projection on mismatch.

## Preview safety

`Plugin.CurrentActor` checks login, game state, local content ID, object address and index 0. During GPose the actor must additionally be a player copy at object index 201 with a distinct address, the same name and home world, and the original local actor still present. The selected target is never used. Missing or changing identity blocks preview. Character creation, logout, zone changes and detected cutscenes also block entry. Identity changes end the session. An explicit wear rule applies only to its character library. Automatic wear and wardrobe previews pause during GPose.

For GPose picking, the viewport derives a model-space sight line from the view-projection matrix, checks it against Dalamud projection and confirms the hit at the pointer. The independent camera is read only. The normal camera controller restores saved values only for the camera it owns.

Outfit fit adds a final, temporary slider layer, subject to separate consent, the active rig, masks and locked layers. Five named controls accept integer hundredths in the range −25 through 25. A lease ties the overlay to one character and expires after eight seconds without refresh. Keep can remember an explicitly linked preset revision. Fit effects remain outside the character document. Fit inspection uses one-use, short-lived tickets keyed to the lease, editor revision and rig. The reply contains counts by area and equipment slot. Mesh data stays in Forma.

In the reviewed [ProfileManager](https://github.com/Aether-Tools/CustomizePlus/blob/ff7336169bb176e02b46374eccc136e74ae1c2c7/CustomizePlus/Profiles/ProfileManager.cs#L436-L575), `AddTemporaryProfile` replaces a matching temporary profile. `GetActiveProfileByActor` omits temporary profiles. Public queries may also omit the global default. An empty response alone cannot authorize a preview.

1. `CustomizePlusIpc` requires exactly one loaded Customize+ instance and IPC 6.4. It reads `General.GetApiVersion`, `General.IsValid`, `Profile.GetActiveProfileIdOnCharacter`, `Profile.GetByUniqueId` and, as needed, `Profile.GetTemplates` in the `CustomizePlus` namespace.
2. `ProfileObserver` uses .NET reflection on known assembly versions to inspect the existing service. It checks the active template editor, actual identity and temporary entry even when hidden. Effective profile queries include the global default. Unknown or ambiguous states block writes. Internal types are version-specific.
3. Before every change, `TemporaryProfileManager` compares character, active base ID, stored serialized content and preview ownership. It rechecks the confirmed ID afterward and verifies the base roughly every 500 ms even without mouse input. Only `CustomizePlus.Profile.SetTemporaryProfileOnCharacter` applies a preview.
4. Removal uses only the GUID confirmed by Customize+ through `CustomizePlus.Profile.DeleteTemporaryProfileByUniqueId`, including during `Alt` comparison, shutdown and errors. The running plugin retains the ID after failure until removal succeeds. Pending cleanup blocks new sessions.
5. Settings display read-only templates. Only a confirmed gallery action creates a standalone template from a saved Forma version via `Template.Load` and `TemplateManager.Clone`. This internal interface requires the verified Customize+ assembly. Conflicts prevent writing. Ambiguous results receive no automatic retry. Profiles remain unchanged and inactive profiles stay inactive. Clipboard export remains separate.

**Remaining limitation.** IPC 6.4 has no atomic write conditional on an unchanged previous profile ID. The fork alone cannot close the gap between the last check and application. A competing plugin, connection failure during a write or unexpected unload may prevent safe rollback. Forma never deletes a preview without a confirmed ID it owns. Avoid concurrent editors during testing.

## Versions and lifecycle

| Check | Expected value |
|---|---|
| `ffxivgame.ver` beside the executable | `2026.11.25.0000.0000` |
| FFXIVClientStructs MVID | `8c73f916-1491-4df6-adff-6c61588a7cfb` |
| CustomizePlus MVID | `03526fd5-f2de-4ab4-a110-2e53140511d3` |
| ECommonsLite MVID in the same load context | `402f3040-f3a5-47d6-b4dd-6242e94d3194` |

An MVID identifies a specific .NET module build. A replacement with the same displayed version can have a different identifier. Recheck structures and contracts after updates. The generic version in the manifest lets Forma display its compatibility message.

Unloading unregisters the main window, command, IPC providers and event subscriptions. About 2.5 seconds without a UI callback ends an active session. Camera values return to the previously identified camera object. Speed control is requested on first use and disabled on release. Forma records previous animation values for the character and individual tracks. It never writes to a stale address after the character disappears.

## Editing pipeline

- `IEditorEnvironment` supplies the skeleton, storage location and session controls. `IEditorViewport` separates mouse ray, projection and input state. The shipped environment is the live game. These interfaces allow future separate views.
- `LiveModels` captures loaded model paths and attribute and shape masks. `LiveSurface` reads and processes local game archives or absolute local MDL paths in the background. Forma never writes model files.
- `SurfacePicker` partitions triangles spatially. Picking skins affected vertices to the current pose using bone weights. Hits return position, depth and weights interpolated from three vertices. Back-projection verifies position.
- `HighlightRegion` groups the visible area independently of editing weights. `RegionSurface` caches weights per model and projects them in the current pose. `RegionMask` uses a depth buffer of up to 80 × 80 samples and smooths edges, allowing lids to occlude the iris. The cursor selects only the region.
- For brushes, `SurfaceHighlight` projects up to 160 neighboring triangles per target onto a 33 × 33 local grid. Radial falloff fades to the edge. Rings indicate brush size. `HighlightOverlay` draws both highlight types using shared colors at cell boundaries.
- Fine adjustment limits automatic linked motion by lip, lid row, iris and nose area. Distance uses moving skin points where possible. Saved angles belong to the current game camera and expire on reset. Face Studio interpolates weights at the pointer and lights the head in a separate window.
- `SurfaceTargets` retains depth per mesh and identifies facial influences on head hits. Local controls in the front facial layer precede supporting head bones. Similar weights use distance to the moving skin point. A hand in front limits the search. Cycle other allowed targets with `Ctrl` + wheel. The modifier is configurable.
- For rigid head surfaces, Forma measures facial landmark distance to the mouse ray. Eye spacing sets model-space reach. With missing skin weights, `LandmarkHighlight` approximates shape from available controls. Both nostril wings bound the fallback for a rigid nose tip. Insufficient points produce a small control ring. Triangle area weighting limits bias from dense teeth or eye geometry.
- Anatomical filters apply to targets and linked neighbors. Direct mode keeps automatically linked facial bones within the selected region. Only existing bones can move. A rigid mod surface lacking suitable weights may remain unchanged despite correct picking.
- Limits are 32 MiB per model file, 128 MiB per load, 450,000 vertices and 800,000 triangles in the picker. Models are normally checked every 1.2 seconds. Missing bindings or invalid rest poses trigger anatomical fallback. Clothing, LOD, transparency and custom skeletons can affect accuracy.
- `SmartSculptService` combines anatomical mappings, surface contributions and proximity. `BrushEngine` uses radius, hardness, strength, mask and current tool. Mirror pairs are processed once per change. The skeleton and Customize+ transforms constrain the effect.
- `EditorModeManager` switches tools. `Sculptor` holds the shared document. `LayerComposer` adds offsets, chains quaternion rotations and multiplies scales according to layer strength. Discrete inheritance options apply from 50%. Natural limits start enabled. Hard limits guard against extremes.
- `EditorSession` batches changes and sends a changed preview at most once every 50 ms. Normal updates include the base and currently usable results. Masks and layers stay in the Forma file.

## Data and services

A session supports 32 layers and 100 undo steps with bounded memory. The library stores up to 1,000 shapes with 20 previous versions each. Up to 24 checkpoints supplement the latest draft. Changes autosave after about 1.5 seconds. Additional backups run roughly every three minutes, on manual saves and on exit. Identical consecutive states are skipped.

Document version 2 converts supported older data on read and blocks unknown newer versions. Saving uses a temporary file in the destination directory and atomic replacement with `.bak`. Recovery preserves a corrupt primary file as `.damaged`. If both primary and backup are corrupt, Forma preserves them instead of writing empty defaults.

Local IPC exposes `Forma.ApiVersion` returning 1, `Forma.GetShapes` and `Forma.GetWornShape`. Both `Forma.WearShape(string)` and `Forma.TakeShapeOff` return a Boolean status. Writes require explicit permission in settings, the framework thread and a closed editor. Automatic outfit mapping and further plugin integrations are future extensions.
