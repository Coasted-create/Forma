# Forma 3.7.1-dev · Codex, Claude Code and Claude Desktop

## Quick start

Extract `Forma-3.7.1-dev.zip` and follow the [installation instructions](../README.md#manual-installation-and-first-steps). Install PowerShell 7 and sign in to your chosen app on the same PC under the same Windows account. Forma needs no login credentials.

1. Open `/forma`, choose **Start live editing** or **Restore draft**, then open **Settings → AI Assistant setup**.
2. Select your app and grant only the permissions you want. **Assistant · automatic previews this session** enables editing. **Share face on request** allows images. Full-body views and automatic angles are optional.
3. Enabling any permission starts a local status check. **LIVE + AI** indicates open access. Choose the button for your app.

| Button | Next step |
|---|---|
| **Open Codex** | Forma prepares the project and opens a local desktop chat via [`codex://new?path=…&prompt=…`](https://learn.chatgpt.com/docs/app/commands). Review and send the starter prompt yourself. If the desktop app is missing, Forma tries the Codex CLI. |
| **Open Claude Code** | Forma starts an interactive terminal in the prepared folder. Enter your first request yourself. |
| **Install in Claude Desktop** | Forma registers the local server as described below. Fully quit and reopen Claude Desktop. |

Review the files before trusting the project and approving the local Forma server. Send “Call `forma_status` and list my permissions.” Forma distinguishes the first client request from its local test. Check the reply in your app.

Keep the editor open and try “Make my nose slightly narrower and my upper lip a little fuller. Leave the lower lip unchanged.” Under **Layers**, adjust the strength of the new `Assistant ·` layer or hide it. **Undo** reverses the last step. Save the shape to your library only if you want to keep it.

**Disconnect** or disabling the last permission revokes access and leaves the editor and layers open. Ending live editing removes the temporary preview. Local draft backups include chat layers. Changing zones or characters, losing preview access or restarting the plugin disconnects the client. Every session starts with permissions off.

## Claude Desktop setup

Only clicking **Install in Claude Desktop** authorizes changes to `%APPDATA%\Claude\claude_desktop_config.json`. Forma backs up an existing file before editing, adds `forma` under `mcpServers` and preserves other settings. If a different entry already uses that name, Forma leaves it intact. Compare it with the example under **Manual setup**. Fully quit and restart Claude Desktop after changes.

To uninstall, remove only the server entry Forma created and restart Claude Desktop. **Disconnect** revokes session access while retaining the entry for future use.

## Manual setup

Copy the folder path, example configuration or starter prompt under **Manual setup**. Open the prepared folder as a local project in Codex or Claude Code. For Claude Desktop, copy only the `forma` entry under `mcpServers`.

Forma creates a separate project for each app under `%LOCALAPPDATA%\Forma\Assistant`. The scripts `tools/FormaMcp.ps1` and `tools/FormaChat.ps1` connect the app to Forma via the Model Context Protocol (MCP).

| App | Instructions | Project configuration |
|---|---|---|
| [Codex](https://developers.openai.com/codex/mcp/) | `AGENTS.md` | `.codex/config.toml` |
| [Claude Code](https://code.claude.com/docs/en/mcp) | `CLAUDE.md` | `.mcp.json` |
| [Claude Desktop](https://modelcontextprotocol.io/docs/develop/connect-local-servers) | `README.md` | Copy from `claude-desktop.example.json` |

Keep the workspace in place. Prepare it again after updates or changes to the PowerShell path. Forma reuses unchanged folders and creates a new one on conflicts. Update the Claude Desktop entry if necessary.

Share only the original ZIP. Workspaces contain machine-specific paths. Each person should create their own.

## Troubleshooting

- **Old tail tools.** A project created by Forma 3.6 can read the new `forma_controls` response while its own PowerShell server still rejects `tail` and rotations beyond ±15°. Reload Forma in Dalamud, enable assistant editing and use **Settings → AI Assistant setup → Open Codex** or **Open Claude Code**. Start in the newly prepared project. A new chat in the old folder can still launch the old server. For Claude Desktop, update its entry using the wizard and restart the app.
- **Check both versions.** For this build, `forma_status` through MCP should show `pluginVersion` and `mcpServerVersion` both equal to `3.7.1`, `schemaVersion` and `pluginSchemaVersion` both equal to `2`, and `schemaCompatible: true`. A missing server version means the caller did not supply it. The direct PowerShell client has no MCP server and leaves these fields null. An older plugin may omit the version entirely.
- **Correct versions, stale tool list.** Check `tools/list` for `forma_preview.tail` and `validateOnly`. If missing, reconnect the MCP server and start a fresh chat in the new project. Restart the host app if it still shows the old list. For a manually configured server, replace **both** scripts from the same package and restart that server. Reloading the game plugin alone leaves existing PowerShell processes running.
- **Missing PowerShell.** Check that PowerShell 7's `pwsh.exe` is available. Windows PowerShell 5.1 is insufficient.
- **Local check fails.** Start live editing, grant at least one permission and run only one copy of Forma.
- **Local check passes but tools are missing.** Check project trust and MCP status in the app. Use **Manual setup** to open the specified project in Codex or Claude Code. Check the Claude Desktop entry and restart the app completely. A browser-only session on another PC cannot reach this local connection.
- **Session or revision changed.** Check status and visible layers again. An edit may have arrived before disconnection.

## Designer and combined styling

**Designer** keeps named briefs in Forma's configuration. A brief stores desired style, things to avoid and preferred intensity. Only the active preferences and current feedback are included in authorized control results. Use masks for features that must stay unchanged. Style guidance is advisory.

**Side by side** can capture two local views manually. **Compare requested assistant views** pins the first matching view and compares it with the most recent view. A change of angle, scope or facial feature starts a new pair. Disconnecting clears the followed pair. Closing the editor clears local images. Nothing can retract results already delivered to a client.

For character and wardrobe work in one chat, use the newly generated **Forma Closet 2.8** project. Open `/formacloset setup`. Grant only the actions needed on each side. The paired client uses `closet_view` for permitted character crops and `closet_designer` for status, controls, previews and undo. A selected outfit can also hold a specific version of a saved shape through `closet_shapes` and `closet_configure`. Shape previews require the wardrobe permission under `/forma closet`. Saving and keeping remain in the plugin UI.

Run setup again after this update so the generated client knows the new options. For a fit review, start a temporary look in normal play. Grant only the views needed for the request. Ask for front, side and back checks, then a single adjustment and a fresh view. Closet limits live corrections per session, including changes to options and dyes. Set the limit to zero for previews without corrections. A temporary fit needs both wardrobe and outfit-fit permission in Forma, plus the paired edit permissions. The reference matcher, local design generator, saved character packages and Closet lookbook do not send their pictures to the assistant.

## Refine specific layers

A small follow-up can use `relative=true`, an authorized `layerId`, a title and slider deltas between −0.25 and 0.25. For example, `{"title":"Softer contour","layerId":"<current managed layer>","relative":true,"sliders":{"hips":0.02}}` is the edit payload. Include the current editor session and revision in the tool call. Use only keys returned by controls. An edit that exceeds a limit is rejected in full.

Editing permission exposes `style`, `review`, `activeSliders`, `perControlSliderRanges` and `assistantLayers` in `forma_controls`. Only `managed` indicates direct edit access. Individually authorize older or manually modified `Assistant ·` or `Codex ·` layers under **Layers**. Disconnecting or loading a preset revokes this access.

With `layerId`, `forma_preview` overwrites specified values in that layer and retains unmentioned controls. Include every desired axis and transform for each specified bone. Set `strength` from 0 to 1 to change layer strength. Use `replace=true` to replace the entire authorized layer. Hidden and locked layers cannot be edited directly. Protected areas remain locked. Corresponding facial sliders cannot increase their combined value beyond 1.5 per side and direction.

For alternatives, use this `edit` payload.

```json
{"title":"Two nose shapes","variants":[{"title":"Subtle","sliders":{"nosewide":-0.08}},{"title":"Narrower","sliders":{"nosewide":-0.16}}]}
```

Choose a variant under **Layers**. For a fully authorized group the app can also send `title`, `layerId` and `choose=true`. Groups contain two to four layers with the first initially visible.

## Views on request

Hover over **Share face on request** to inspect the crop. Full-body permission adds head-to-toe captures. Framing includes visible ear and tail joints where space allows. A brief notice appears on request.

### Camera options

With `faceAngles=true` and `camera=forma`, `-View Face` supports `Front`, `FrontLeft`, `Left`, `FrontRight` and `Right` without full-body permission. With `features=true` add `-Feature Eyes|LeftEye|RightEye|Brows|Nose|Lips|Chin`. A single eye requires a front or same-side view. Repeat the angle and feature for comparisons. Only `matchedLens=true` confirms lens reuse. Lighting, expression and posture can still change.

**Current view (`Current`).** Frame your character with a small margin. Adjust distance if cropped or too small. Forma never moves the camera for this option, even with automatic angles enabled.

**Current view with Cammy.** When [Cammy](https://github.com/UnknownX7/Cammy/blob/master/FreeCam.cs) is loaded, the **Camera** toggle runs the fixed command `/cammy freecam`. Choose your angle in Cammy. Shared views use that perspective. Closing Forma preserves Cammy's state. Chat cannot toggle or freely position Cammy.

**Automatic angles with Forma.** Stop Cammy freecam and enable **Allow automatic camera angles** under face sharing. Check that Brio or Ktisis is idle in the camera panel. Try a back view (`-View Body -Angle Back`). Forma rotates the camera, temporarily adjusts field of view and pitch if needed and can increase distance within game limits.

Other areas of the game world may briefly appear during movement. Forma captures only a valid final frame containing the requested area, then restores the camera. Dragging cancels movement. Your own zoom takes priority.

Each request returns at most one JPEG. It may show game UI, player names, text or other people. Plugin windows draw after capture. Check the contents before granting access. Image sharing and automatic previews are independent.

Forma saves no capture to disk or gallery. The requesting app receives the image and may send it to the conversation for processing. Revoking permission discards pending captures. Images already delivered remain in chat.

## Local access

While permissions are active, any program under the same Windows account can use the permitted functions through the named pipe `Forma.Codex.v1`. Access extends beyond this chat. No TCP port or API key is required. Image-only access allows status and views. Editing access allows status, controls, previews and undoing the last unchanged chat step.

Editing requires an open live session. Requests may fail or expire while typing, dragging or comparing. Document changes, layer selection changes and skeleton reloads invalidate stale requests. After connection failure, check status and layers before retrying because the last edit may already have succeeded.

## Tools in Codex and Claude Code

| Tool | Purpose |
|---|---|
| `forma_status` | Check plugin and MCP versions, schema compatibility, session, revision, readiness and permissions. |
| `forma_controls` | List available sliders, bones and masks. |
| `forma_view` | Receive an authorized image directly via MCP. |
| `forma_preview` | Create a layer, refine an authorized layer or compare variants. Use `validateOnly: true` to check a proposed edit without applying it. |
| `forma_undo` | Undo the last unchanged chat step. |

Views, previews and undo require current `session` and `revision` values. After an edit, confirm completion with a fresh status showing the same session, returned revision and `pending=false`.

## Local client interface

All three apps use the bundled PowerShell 7 client `tools/FormaChat.ps1` through the local MCP server over standard input and output (stdio). These examples are for manual checks and integration. Configured apps make the calls themselves.

Refresh status before requesting a view. `views` can be `off`, `face` or `face+body`. Request `-View Face` or `-View Body` only when `viewReady` is true. The `jpeg` response field contains Base64 image data. Pass the JPEG to the conversation without printing Base64.

With `angles=true` and `camera=forma`, `-View Body` also accepts `-Angle Front|FrontLeft|Left|BackLeft|Back|BackRight|Right|FrontRight`. Left and right refer to the character. The default `Current` never moves the camera and remains available with `camera=cammy` or `blocked`. Permission expires with the session.

```powershell
$state = & .\tools\FormaChat.ps1 -Status | ConvertFrom-Json
if ($state.ok -and $state.viewReady) {
    $image = & .\tools\FormaChat.ps1 -View Face -Session $state.session -Revision $state.revision | ConvertFrom-Json
}
```

```powershell
# From the Forma project directory
$state = & .\tools\FormaChat.ps1 -Controls | ConvertFrom-Json
if ($state.ok -and $state.ready -and $state.sliders -contains 'nosewide') {
    $edit = '{"title":"Slightly narrower nose","sliders":{"nosewide":-0.1}}'
    $result = & .\tools\FormaChat.ps1 -Session $state.session -Revision $state.revision -EditJson $edit | ConvertFrom-Json
}
```

Then run `& .\tools\FormaChat.ps1`. An accepted result with `pending=true` awaits the normal Customize+ update. Verify the same session and revision with `pending=false`. `temporary` indicates an active temporary preview. Status confirms processing. Judge the visual effect separately on the model. Use `-Undo -Session $result.session -Revision $result.revision` while this is still the last unchanged chat step.

Each request is one UTF-8 line of up to 16,384 bytes. `title` names the new layer. `sliders` accepts up to 64 values from −1 to 1, applied to both sides in addition to existing layers. `bones` accepts up to 128 distinct named controls with the following fields.

| Field | Meaning |
|---|---|
| `name` | Required name from the current control list |
| `moveMm` | Body axes in lateral, upward and forward order. Maximum per axis is 5 mm for the face or 20 mm for the body. A pinned tail root permits zero movement. |
| `turnDeg` | Local rotation around Y, X and Z. The normal limit is ±15° per axis. Connected tail joints use the document limit of ±45°, ±60° or ±90°. |
| `scalePct` | Relative local X, Y and Z scale, up to ±20% each |
| `mirror` | Set `true` to mirror onto the matching counterpart. Defaults to `false`. Editor symmetry stays unchanged. |

An invalid, protected or unavailable control rejects the entire request. Normal combined-result limits and the 32-layer cap still apply.

## Tail controls

Open the [updated assistant project](#troubleshooting) and grant editing access. Body sharing is optional for a visual check. To check a Shiba curl, read `forma_controls` and confirm `ready`, `tail.available`, `tail.editable` and `shiba` in `tail.presets`.

Replace the two placeholders with the current 32-character values from that reply and call `forma_preview`.

```json
{
  "session": "<session>",
  "revision": "<revision>",
  "title": "Shiba curl",
  "validateOnly": true,
  "tail": { "preset": "shiba", "baseLocked": true }
}
```

Expect `validated: true`, `applied: false` and the same revision. Forma performs the same rig, permission, layer and ownership checks on a candidate document and discards it. No undo step, image or profile write is created. The direct client supports `-ValidateOnly` with `-EditJson`. Validation uses a separate pipe operation so an older plugin rejects it safely.

The Shiba preset requests 73% length, 108% thickness, 16% fluff, 310° curl, 90% radius, 0° direction, a 10% start and 18° tip curl. The reply includes `tailFit` before blending and `plannedTailTurnDeltaDeg` for changed joints after blending. These are calculated profile changes. Animations and mesh weights can affect the visible result.

**Already shortened the tail on another layer?** The default preset shortens it again. If a combined scale or angle limit would be exceeded, try the following `tail` object with the same validation request. It keeps existing segment spacing, spreads the bend across the full chain and skips extra tip rotation. Check `plannedTailAttachmentShiftMm` for the expected displacement of the locked base, normally 0 mm.

```json
{
  "preset": "shiba",
  "baseLocked": true,
  "lengthPct": 100,
  "radiusPct": 100,
  "startPct": 0,
  "tipDeg": 0
}
```

To apply a temporary preview once requested, omit `validateOnly` while the session and revision still match. If either changed, inspect the current state again. To check a single joint instead, replace the entire `tail` entry with `"bones": [{"name": "n_sippo_e", "turnDeg": [0, 0, -30]}]`. The server accepts rotations within ±90°. Forma enforces each joint's current limit, mask and combined pose. For example, a 61° turn on a joint capped at 60° identifies `bones[0].turnDeg[2]` and the allowed range.

| Field | Range and effect |
|---|---|
| `preset` | Choose a listed key, or use `reset` to restore neutral shaping. A preset replaces this layer's tail settings before explicit values apply. |
| `baseLocked` | `true` protects the attachment for this edit. `false` requires the attachment to be unlocked already. Omit to use the editor lock. This field never changes the saved lock. |
| `lengthPct`, `thicknessPct`, `fluffPct` | 55–145, 65–140 and −30–30. Neutral values are 100, 100 and 0. |
| `curlDeg`, `startPct` | Signed total bend up to the reported maximum, capped at 720°. Starting later along the tail (0–100%) reduces capacity. |
| `radiusPct`, `directionDeg`, `tipDeg` | 70–130% curved segment spacing, −180° to 180° around the tail and ±90° extra tip bend. Zero direction bends up, ±90° sideways. |
| `spline` | Six numbers from −1 to 1 for two cubic Bézier guides and the tip, ordered as x1, y1, x2, y2, x3, y3. The base is fixed at the origin. Changes in tangent add to the curl. |

Use `layerId` to refine a managed layer. Omitted values stay unchanged unless you specify a preset or replace the layer. Use `strength: 0` with a layer ID and title to mute the complete layer. Tail controls are absolute within each layer. They support alternatives and share undo with manual edits.

For individual bones, resolve each `bones[].limits` key in `boneLimits`. Read `tail.bones` for current joint margins and maximum direct mesh weights. A joint with zero direct weight can still move a weighted descendant. A null weight means mesh information is unavailable. The layer's `tailFit` reports planned curl, tip, saturation and joint angles before strength and other layers. `appliedTurnDeltaDeg` describes the composed Customize+ profile. Confirm the visible result separately with a permitted body view. The assistant cannot change the user’s attachment lock or rotation limit.

## Checking live facial changes

New facial slider layers calibrate automatically when face mesh weights are available. Check `adaptiveFace.meshAvailable`, the supported keys in `adaptiveFace.sliders`, and `assistantLayers[].adaptiveFace` through `forma_controls`. To upgrade or recalibrate an existing managed layer with the user's agreement, call `forma_preview` with session, revision, title, layerId and `adaptFace: true` only. The operation retains slider values, changes their response and supports undo. Refresh an older assistant workspace if its tool schema lacks the new option.

After an MCP preview or undo, wait for `pending=false` and `viewReady=true` before requesting a photo. For facial bone changes Forma waits for three fresh pose samples after dispatch. The ready flag indicates that the editor accepts another edit. Neither flag proves a visible pixel change.

`forma_controls.faceReadback` compares the most recent MCP edit with the pose immediately before it. The comparison expires when the rig, document or editing session changes. The requested and observed translations use bone-local XYZ axes in millimetres. Scale changes use percentages. Scaling a lip bone can leave its pivot stationary. The motion and scale variation fields give the largest departures from the latest observation over up to 12 samples. Head translation and rotation are removed. Facial animation and other moving bones can still affect the result. The peak face weight is the maximum influence found in loaded face geometry, when available. It cannot establish how much of the visible surface changed. Reports are capped at 48 changed facial bones.

`review.shape.ControlsChanged` counts calculated differences from the base profile across the entire document. `PairsMeasured` counts mirror comparisons. Neither is a count of verified transformations.
