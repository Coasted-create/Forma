# Forma 3.7.1.1 · Development build

This patch fixes a shared UI state leak when upgrading or recalibrating a face in **Layers**. Check the version at the bottom of the welcome screen. If multiple plugin windows are already faded and unresponsive, save any pending work you can, exit FFXIV normally and relaunch through XIVLauncher. Keep your settings and drafts. The assistant protocol and workspace remain on 3.7.1.

## Updating the AI assistant

After reloading Forma, use **Settings → AI Assistant setup → Open Codex** or **Open Claude Code**. Start a chat in the new project. Older projects can read current controls and still reject tail presets or turns above 15°. For Claude Desktop, update the server entry in setup and restart the app.

Check `forma_status` for plugin and server version `3.7.1` and schema `2`. You can now [check a Shiba curl](docs/CHAT.md#tail-controls) with `validateOnly: true` before applying it. Errors identify the rejected field and its allowed range.

## Tail shaping in the editor

Start a new layer, then open **Sliders → Extras → Tail** and choose **Shiba curl** or **Spitz curl**. Use **Length** to shorten the tail, **Thickness** to set its width and **Fluffiness** to add volume through the middle. **Lock tail attachment** starts on. It keeps the base in place while you bend the tail. Check for intersections against the back and clothing from the side and behind.

| Mode | How to shape a tail |
|---|---|
| Direct | Choose **Move**, grab the tail and drag across it to bend a segment. Scroll to adjust width. **Bend on drag** and **Width only** can be switched off independently. |
| Points | Select the tail in the anatomy filter. Drag a single joint around its parent or select several points for regular group transforms. |
| Precision | Select a joint, use the gizmo or enter its rotation. The document allows ±45°, ±60° or ±90° per axis. The default is ±90° for a compatible tail. |
| Sculpt | Use **Pull** for bends, **Inflate** or **Shrink** for width and **Smooth** for transitions between manual edits. A mask protects downstream joints from inherited bends. |
| Sliders | Adjust curl, radius, direction, start and tip. Expand **Bend curve** and drag the two guides or gold endpoint for a custom curve. Ctrl-click a slider to enter a value. |
| Custom | Combine tools from those modes. Switching modes retains your layers, masks, selection and undo history. |

Radius changes the spacing along the curved part. A later start leaves fewer joints to turn. A 360° setting describes accumulated rotations. The actual outline depends on the rest pose, fur weights and animation. **Spitz double curl** requires at least 660° of available rotation. Forma uses the existing skeleton and leaves the game's animation and physics systems in control.

On a connected, unbranched tail Forma detects up to 32 joints. When mesh weights are available it distributes the bend through the last weighted joint. Other joints stay accessible in Precision. Saved layers retain their fitted endpoint. Choose **Refit curl to current mesh** if a changed model needs a different endpoint. The original **Bigger tail** slider and older drafts still work.

**Reset tail shaping** clears these sliders and the curve on the active layer. Manual joint changes stay on the layer. Save a full Forma shape to preserve editable settings, or a Tail feature to reuse the combined result. For assistant editing, reopen **Settings → AI Assistant setup** and launch your app again to refresh the [MCP tools](docs/CHAT.md#tail-controls).

## Adaptive facial sculpting

New facial slider layers use the loaded face mesh to adjust movement and scale. The eye controls can move weighted eyelids even when the eye pivots have no direct influence. Lip controls add forward movement, and cheek controls combine movement and volume. The slider range and existing safety limits are unchanged.

Existing facial layers retain their original response. In **Layers**, select an unlocked, visible facial layer and choose **Upgrade to adaptive face**. Use **Undo** to compare with the original. After changing face models, **Recalibrate face** updates the selected layer. If the mesh is unavailable, the original controls remain usable.

For high-detail comparisons, request the same automatic face angle twice. Forma measures the vertical camera response before optical zoom. Current views preserve the existing framing and can have fewer pixels. Assistant captures are held in memory and sent to the requesting client. Forma does not write them to a screenshot folder.

Automatic face and body views fit the camera to the projected character. At a distance, Forma uses eye positions to guide zoom and verifies the face again before capture. The game HUD hides temporarily for assistant captures. Shadow correction affects only the image. Crops keep their native resolution up to 1,536 pixels on the longest side and may shrink to fit the 180,000-byte reply limit. Scenery and other players can still obscure the character.

## Install via Dalamud

Enable **Customize+** first. In `/xlsettings` → **Experimental** → **Custom Plugin Repositories**, paste this URL, press **+**, enable the entry and save.

```text
https://raw.githubusercontent.com/Coasted-create/FormaPlugins/main/repo.json
```

Open `/xlplugins`, search for **Forma**, install it and run `/forma`. For automatic updates, right-click the installed plugin and select **Always auto-update**. Disable any development copy before installing from the repository. This feed also includes [Forma Closet](https://github.com/Coasted-create/FormaCloset), which can be installed independently.

This development build targets Dalamud API 15, game version `2026.11.25.0000.0000` and Customize+ 2.2.1.3. End a preview with `/forma stop`. See [release publishing](scripts/README.md) for feed maintenance.

**Forma is a standalone live editor for your own FFXIV character.** Shape your character in editable layers using the mouse, control points or sliders. Customize+ displays the result in game.

In-game validation is pending. Read the [quick in-game checklist](docs/IN_GAME_TEST.md) before you start.

## What's new in 3.6

Start with **Designer → Create three designs**. Try “soft, elegant, slightly narrower nose” and enter “eyes and lips” in the protected features field. Check the proposed controls, set the intensity and create the alternatives. Select each design and use **Capture** from the same angle to compare them. Refine the chosen design or undo the change.

| Milestone | What you can do |
| --- | --- |
| 3.0 · GPose | Enter GPose first, then open `/forma`. Start when Forma recognizes your own copy. Freeze it if needed. Switching to GPose or leaving it ends the old preview. Reopen the draft in the new context. |
| 3.1 · Face Studio | Try diffuse textures, use **Face controls** for eyes, nose and lips, and test Smile, Blink, Surprise or Pout on a copy. |
| 3.2 · Reference | Combine front and side measurements. Drag the estimated points to correct them, uncheck protected features and adjust **Strength** before trying a new layer. |
| 3.3 · Body Studio | Review clothing and hair with local material colors, opacity, lighting and poses such as Stride, Seated and Crouch. |
| 3.4 · Smart sculpting | Turn on **Follow muscle groups** for connected edits. In natural mode use **Protect joints** to limit motion by joint spacing and keep paired pulls balanced. |
| 3.5 · Designer | Turn English or German descriptions into three editable versions using local style and feature keywords. Use Codex or Claude for free-form interpretation. |
| 3.6 · Presets | Organize profiles in **Collections**, compare revisions in **Visual timeline** and copy a character package with optional history. Use **Paste a shape** to import a separate profile. |

A character package contains the Forma shape, layers, names and tags, including collection names. Check these before sharing. Pictures, local IDs and installed mod files stay out. An outfit code is separate. The timeline shows scale bars when no picture was saved.

## Getting started

Existing drafts and preset versions stay in their own library. For a first session, open `/forma` and select **Start with a guided tour**. In the editor, **Guide** opens the same tasks and **?** explains the current section. Short windows use two menus for the mode and section.

| Goal | Where to start |
| --- | --- |
| Match facial proportions | In **Reference**, load two front views and choose **Auto-mark face** on each. Check the marks, especially around makeup and hair. If needed, place both pupils first and select **Find remaining marks**. Drag any point to correct it. The comparison measures proportions and cannot predict a likeness. |
| Inspect your model | In **Studio → Open body studio**, enable **Textures**. Inspect the mesh count, switch lighting and background, try a pose or hide a piece. Unsupported materials use a neutral fallback. Game shaders, hair transparency and dyes can look different. |
| Refine a look | In **Designer**, save named style preferences, set the intensity, describe what to avoid and add feedback. Capture A and B locally or opt into comparing the first and latest matching assistant views. |
| Edit a specific region | Choose an area or use **Tools → Custom bone groups** in a surface, point or precision mode. Build a group from selected points, a feature and its mirrored partners. Focus it before sculpting. Masks and symmetry still apply. |
| Check a different rig | Inspect **Settings → Compatibility and performance**. Model and skin tags are clues. In **Presets**, review unavailable controls, choose replacement bones and use **Save compatible copy**. Unmapped edits can be omitted from that copy. The source stays intact. |

## Use Forma with Forma Closet

1. Install [Forma Closet](https://github.com/Coasted-create/FormaCloset) from the same feed. It needs Penumbra and Glamourer. Either plugin can run on its own.
2. Save a whole-character preset in Forma. Open `/forma closet` and enable **Allow wardrobe IPC to wear saved shapes**. This allows local wardrobe plugins to check model tags and list, preview and wear saved shapes. It stays off by default.
3. Pick a look in Closet, select the Forma preset and revision, then **Try on**. A linked preview pauses the current editing layers. **Revert** brings the draft back. **Save** records a reference to the preset with the outfit. It does not duplicate or export your shape.
4. Only confirm **Keep** when you want the active Penumbra collection and Glamourer equipment changed and the preset remembered for this character. If Forma is open, it returns to your draft first and wears the saved shape when you close the editor. Undo in Closet checks the same character, collection and shape revision.
5. For a combined chat, open `/formacloset setup` and prepare a fresh Closet client project. Enable the matching view or edit permissions in Forma and in Closet. [See the combined workflow](https://github.com/Coasted-create/FormaCloset/blob/main/docs/STYLIST.md). End the linked try-on before asking for edits to the underlying draft.

For a small clothing adjustment, also enable **Allow temporary outfit fit adjustments**. In Closet 2.8, open **Temporary outfit fit** and apply a change to the look. These offsets are temporary. Keep the editor open for live mesh inspection. Closet can also run its own pose checks without Forma. Linked try-ons require normal gameplay outside GPose.

## Reference images

Open **Reference → Match a reference**. Select **Browse files**, drag a single JPG or PNG from Explorer onto the left pane, or copy a picture and click **Paste image**. **Ctrl+V** works while this window has focus. You can also paste a local path and press Enter. Files may be up to 16 MB. A screenshot from **Win+Shift+S** works directly from the clipboard.

For a nose comparison, start with two straight-on views. Click **Capture current view** for your character. In each picture click the two pupil centres, then the outer edges of the nostrils. The eye spacing sets the scale. Review the nose-width suggestion, choose a strength and press **Try on a new layer**. No adjustment is applied until you choose it. See **How it works** for the body workflow.

For a second angle, switch to **Side**, load a profile photo and capture the matching view of your character. **Find outline** works best with one subject against a plain backdrop. Mark the nose bridge and underside of the chin for a side portrait, or the crown and sole for body measurements. You can measure either view independently. After an edit, capture a new view before comparing again.

The estimates use local image contrast and silhouette analysis. The percentage measures agreement between the spans you marked. Clothing, hair and perspective can all change the result. Reference pictures stay in memory and are excluded from chat.

## Inspect body parts

The studio excludes the game's low-detail duplicate body. Shared equipment is fitted to the character's skeleton before posing, picking and measurement. **Studio → Open body studio → Parts** lets you inspect individual pieces. A hidden piece can include skin. **Show all** restores the preview. Neither action changes your outfit.

## Common tasks

Keep the existing Dalamud path when updating a development copy. After a reload, open `/forma` and choose **Restore draft** to continue a previous session. Open the **AI** setup again to prepare the new version of the Codex or Claude workspace. Existing projects keep their old tools. For Claude Desktop use the setup button and restart the app.

| What you want to do | Where to start |
|---|---|
| Refine a previous edit | **Layers → Allow assistant to refine this layer** for a restored or manually changed assistant layer. New assistant edits can be refined within this session. Each change supports undo. |
| Compare proposals | Ask for two to four variations, then choose one in **Layers → Compare variations**. Under **Settings → Style and protected features**, select styles, enter custom guidance or mask areas. Masks also constrain manual tools. |
| Compare portraits | Enable face sharing and automatic angles. Ask for the same feature and angle before and after the edit. The client reports whether it reused the lens. Front, both three-quarter views and both profiles are supported. |
| Review changes | **Studio → Character review** shows joint distances, left/right differences and stacked edits. Scan for intersections and pin widths, then scan again in the same pose. The scan lists geometric crossings between meshes, including intentional seams. Expressions are measured over six seconds using available skin landmarks. |
| Inspect the entire model | **Studio → Open body studio** shows a live preview in clay or with local textures. Drag to orbit, use the wheel to zoom and middle-drag to pan. Change the light, backdrop and arm pose without changing the in-game animation. |
| Work from a photo | **Reference → Match a reference**. Load a local JPG or PNG and capture the current character from the front. Mark the same pairs of points in both images, starting with pupil spacing or total height. Review the suggested slider changes, choose a strength and try them on a new layer. The fit is approximate and uses the available rig. These two pictures stay local. |
| Sculpt one area | Pick a feature in **Direct** or **Sculpt**, then use **Isolate surface**. Check symmetry before dragging. **Pinch**, **Spread** and **Relax** augment the brushes. Select **Feature** to keep lids and lips separate. |
| Reuse one feature | Choose a **Save scope** in **Presets**, or select a full preset and open **Mix a feature**. Choose the grid icon for larger pictures. Compare historical versions with the live preview via **Compare versions** and hold **A/B**. |

## Quick start · Codex, Claude Code and Claude Desktop

1. Extract **Forma-3.7.1-dev.zip** in full. Enable Customize+ 2.2.1.3 and add the exact path to `Forma.dll` to Dalamud’s development plugin paths. Keep only one copy active. The assistant uses PowerShell 7 and a local app under the same Windows account.
2. In the normal game world, open `/forma`, choose **Start live editing** or **Restore draft**, then click **AI** on the toolbar or **Settings → AI Assistant setup**. Choose your app. Enable **Assistant · automatic previews this session** for edits. Face, full body and automatic camera access are optional. Forma checks the local connection automatically.
3. Use the button for your app. Review any project trust and Forma MCP approval prompts yourself.

| Button | What happens |
|---|---|
| **Open Codex** | Opens a [local chat](https://learn.chatgpt.com/docs/app/commands) in the prepared project with an unsent status prompt. If the desktop app is missing, Forma tries the Codex CLI. |
| **Open Claude Code** | Opens an interactive terminal in the prepared folder. You send the first message. |
| **Install in Claude Desktop** | Backs up an existing config and adds the `forma` server. A conflicting entry is preserved. Fully quit and reopen Claude Desktop yourself. |

Send “Call `forma_status` and report my permissions.” Forma shows the first client request separately from its local check. **Manual setup** lets you copy the folder path, example configuration or starter prompt. **Disconnect** revokes session access and leaves the editor open.

**Privacy and sharing.** Apps running under your Windows account can use any permissions you enable for this session. Requested views can include nearby players and game UI and may reach the AI service. Share the original release ZIP only. Keep your generated workspace, drafts and profiles private.

## Save a preset to Customize+

Under **Presets**, select a saved shape, choose **Create C+ template**, enter a new name and confirm. Look for it in Customize+ → Templates. This copies the entire saved snapshot, including the starting proportions. It leaves the active profile and existing templates alone. If you want to wear it later, stop the Forma preview and use the new template on its own in a separate Customize+ profile to avoid doubling the original adjustments.

Direct creation uses the internal template manager of the verified Customize+ 2.2.1.3 build. Close the Customize+ template editor first. If unavailable, choose **Copy preset for Customize+** and use the clipboard import button under Customize+ → Templates.

## Your first assistant edit

After checking `forma_status`, try “Make my nose a little narrower and leave my mouth unchanged.” New proposals get their own layers. The assistant can refine layers you authorize. **Undo** reverses the last step. Each person should generate their own workspace. See [setup and troubleshooting](docs/CHAT.md).

## Share views in chat

Enable **Settings → Share face on request** and optionally allow full-body views. Hover over the option to check the frame. You can now request a view in chat without attaching a picture. Access expires at the end of the session. The crop may include other characters and game UI.

You frame `Current` yourself, including when using [Cammy](https://github.com/UnknownX7/Cammy) freecam. Start or stop it under **Camera**. Stop it before requesting automatic angles. See [camera controls and permissions](docs/CHAT.md).

Enable **Allow automatic camera angles** to request any of eight fixed full-body views, such as a back view. If needed, Forma temporarily adjusts the field of view, pitch and camera distance. It captures only a valid frame containing the whole character and then restores the camera. Drag to cancel. Your zoom input takes priority.

## Editing tips

- For expression measurements, use an active animation with surface landmarks. Hair and seams may intersect intentionally.
- Body Studio offers the live pose and six arm poses. In reference matching, mark pupil centers or crown to sole first, then follow the displayed order for the remaining measurements.
- Isolating a surface keeps symmetry active. **Feature** can limit the brush to a single eyelid. **Connected** includes adjacent joints.
- Partial presets contain only the saved values for the chosen feature. This also applies when creating a Customize+ template.

## Edit the face directly

Choose **Direct → Anatomy → Whole face**. Hover over the nose bridge, cheek, eye, brow, upper lip, lower lip and chin in turn. The cursor label shows the next target. The heading on the left shows your last selection. Try a short drag followed by `Ctrl+Z`.

- Click the nose in the face diagram to restrict picking to the nose. **Whole face** restores all facial features. **All areas** enables body selection again.
- **Neighbors** controls how strongly nearby points move together. Feature detection still works at 0% and with Smart Sculpting off. Turn off **Both sides together** to edit one side.
- Use `Ctrl` + wheel to cycle through overlapping targets. **All areas** includes the entire head. The face filter prevents accidental head selection.
- **Direct** highlights the outline of each feature. The nose bridge and both nostril wings form one area. Each lip and eyelid has its own outline. Dragging still edits the selected control point with your symmetry and neighbor settings. In **Sculpt**, the highlight shows the brush radius.
- **Settings → Appearance → Highlight opacity** ranges from 0 to 100% and defaults to 36%. At 0%, selection, labels and brush outlines remain active.
- Click a feature and open **Fine adjustment**. Select a control and set a step size from 0.05 to 2 mm. The four arrows move parallel to the screen. **Toward camera** and **Away from camera** change depth. Undo groups repeated steps in the same direction.

## Face Studio and camera

**Studio → Open face studio** displays a rotatable head. **Textures** uses supported local diffuse maps with a clay fallback. **Face controls → Test expression** affects only the studio copy. Under **Light**, choose soft, side or overhead lighting. Adjust direction, elevation, fill and background separately. Lighting affects only the studio. Dragging the skin edits the live character preview. **Fit** recenters the head at the same angle.

**Camera → Frame face** points the game camera at the face. Right-click to preserve the viewing angle. **Save view** and **Recall** store and retrieve a view for this session. **Normal camera** restores the original view and clears the saved one.

## Update an existing development installation

Keep the existing Dalamud path. Stop any preview with `/forma stop`. Back up the previous build outside the watched folder and update the files in the registered directory. Disable the development plugin before replacing the DLL and matching manifest, then enable it again.

## Manual installation and first steps

1. Extract the entire `Forma-3.7.1-dev.zip` archive. Keep `Forma.dll` and `Forma.json` together.
2. In Dalamud's experimental settings, register the **exact path to Forma.dll** once under development plugin paths. Enable only one version. Avoid using the source directory as a search path because it also contains test builds.
3. Log in to the normal game world with Customize+ enabled. Close other previews and the Customize+ template editor. Forma leaves any detected third-party preview untouched.
4. Open `/forma` and select **Start live editing**. Move the window beside your character. In **Sliders**, try a small hip adjustment and hold `Alt` to compare. Switch to **Direct**, hover over the nose and drag slightly while holding `Ctrl`.
5. Press `Ctrl+S` to open Presets with the name field focused. Enter a name and press Enter. Finish with `/forma stop`. Next time, restore your draft or load a preset.

**Emergency reset** (`/forma reset`) ends editing, requests removal of Forma's temporary preview and disables automatic wear for the currently available character. Saved Customize+ profiles and Forma presets remain intact. If removal is pending, keep Forma loaded until it confirms success. During an IPC outage the running plugin retains the ID for retries.

## Six editing modes

| Key | Mode | Getting started |
|---|---|---|
| 1 | Direct | Left-drag a highlighted surface. Smart Sculpting includes related neighbors. |
| 2 | Points | Filter by region. Hold `Ctrl` to select more points and move, rotate or scale them together. |
| 3 | Precision | Choose a bone in the tree. Drag axes or rings, lock axes, enter local values or copy a transform. Handles support local, body and world axes. |
| 4 | Sculpt | Drag, inflate, shrink, smooth, mask or unmask. Radius, hardness and strength control the effect. |
| 5 | Sliders | Search by region, star favorites, type values or reset individual sliders. Forma shows the compatible subset of 66 sliders. |
| 6 | Custom | Combine surfaces, rotation handles and face sliders. The brush uses its own weights. |

Switching modes preserves the character, camera, selection, layers and history. **Settings** controls color, language, shortcuts, startup mode, symmetry, natural limits and overlays. Forma remembers the last mode by default. Turn that option off to use a fixed startup mode. Use the title bar to collapse the window to the toolbar.

| Input | Action |
|---|---|
| Left-click and drag | Select and shape with the current tool |
| Wheel over target | Scale |
| `Ctrl` + wheel | Cycle overlapping areas |
| `Shift` + drag | Change depth during free movement |
| `Ctrl` + drag | Work at one-tenth sensitivity |
| Right-click or right-drag | Open the context menu or rotate |
| Double-click | Focus an area when camera control is available |
| `Esc` | Cancel a gesture or deselect |
| `Ctrl+Z` / `Ctrl+Y` | Undo / redo |
| Hold `Alt` / `Alt+B` | Show the starting shape / comparison preset |
| `Ctrl+M` | Toggle symmetry |
| `Alt+F` / `Alt+H` | Freeze movement / hide the selected control point |
| `Alt` + arrow keys | Nudge the selection |
| `Ctrl+Tab` | Toggle compact view |
| `Ctrl+Shift+End` | Emergency reset |

Shortcuts require an active session and either Forma focus or an active target. Regular shortcuts pause while typing in chat or text fields. Rebind them under **Settings → Shortcuts**. The chat command `/forma reset` works regardless of key bindings.

## Layers, presets and comparison

- In **Layers**, keep proportions on the first layer and create a second for the face. Adjust strength and visibility to compare. Locking prevents direct edits. Masks protect selected bones during subsequent gestures.
- Under **Presets**, use **Save new** for a separate shape. **Save as next version** retains up to 20 previous versions. Organize presets with categories, tags and favorites.
- [Create a Customize+ template](#save-a-preset-to-customize) to transfer a saved shape, including its starting proportions.
- **Load** replaces editor layers. **Combine** adds layers. Both support undo. Select **A/B** on a saved shape before using `Alt+B`.
- **Variations** supports regional randomization, generations, mirroring and blending. Blending creates a separate layer.
- **History** shows session edits and local backups. Changed drafts autosave roughly every 1.5 seconds. After a crash you can restore the last complete write.
- **Camera** includes views, zoom and motion. The rotatable head preview lives in **Studio**. Expression buttons trigger real in-game emotes that nearby players may see.
- **Wear on login** applies a preset outside editing. It defaults to off. `/forma stop` preserves this choice. `/forma reset` disables it for the current character.

## Sharing and storage

**Copy Forma** transfers layers, masks, sliders and the computed result. **Export Customize+ template** copies the merged result in template format 7, including applicable starting profile values. Review the changes before sharing. Forma codes exclude pictures and the local character ID.

**Paste a shape** reads `FORMA2:`, results from `SCULPT1:` and compatible Customize+ templates from versions 4–7. Import creates a separate Forma preset. Select and load it afterward. Forma rejects corrupt or unrepresentable values. The preview skips missing bones. Compatibility with older templates depends on the data format inside.

Under `%APPDATA%\XIVLauncher\pluginConfigs`, `Forma.json` stores preferences. `Forma\characters\<hex Content ID>\` holds `library.json`, `recovery.json`, backups and optional preview images. By default, saving captures a JPEG face crop. Disable this under **Settings → Local preset pictures**. The crop may include surroundings. The gallery stays local. If you share a view in chat, the app may send the requested game crop to the AI service.

## Requirements and limitations

- Windows x64, Dalamud API 15, .NET 10 and Customize+ 2.2.1.3 with IPC 6.4. This build targets client `2026.11.25.0000.0000` and matching local libraries. Updates may require revalidation.
- With Brio or Ktisis present, camera and animation controls stay locked until you explicitly enable them for the session with other tools inactive.
- Editing uses the existing skeleton. Without usable mesh weights or a matching rest pose, Forma falls back to anatomical points. Check the footer and **Compatibility and performance**. Unusual mods, clothing and transparent surfaces can affect picking.
- GPose support is experimental. Forma requires a verified local copy and compatible Customize+ preview. It never follows the selected target. It restores camera settings that it took control of. Independent GPose and freecam views stay under their own controls.
- Both studios approximate the game materials. Transparent hair, dyes, lighting and mod shaders can differ in game. Pose and expression tests change only the studio model.
- Customize+ has no atomic preview reservation. Use only one editor writing to a character at a time. See [architecture](docs/ARCHITEKTUR.md).
- Read the [game publisher's guidance on third-party tools](https://na.finalfantasyxiv.com/lodestone/topics/detail/36c4d699763603fadd2e61482b0c5d56cb2e4547) before use.

## Development

In the source package, run `./Build.ps1 -Ui -Package` with PowerShell 7.2 or newer for a release build and local checks. Add `-Screens` for a browsable offline test gallery at `artifacts/Forma-Vorschau.html`. References come from `DALAMUD_HOME` or `%APPDATA%\XIVLauncher\addon\Hooks\dev`. The [test report](docs/PRUEFPROTOKOLL.md) covers additional checks against installed libraries and model files. The build writes to `artifacts` without registering a plugin.

Forma is based on Sculpt+ by Coasted-create and contributors. See [LICENSE](LICENSE) and [NOTICE](NOTICE) for terms covering the source, bone table and modifications.
