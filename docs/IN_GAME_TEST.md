# Forma 3.7.1.1-dev · In-game acceptance checklist

**In-game validation is pending.** These are test steps for the development build. See the [test report](PRUEFPROTOKOLL.md) for automated checks.

## Layer controls and window input

1. Start with a fresh game session. Check that the welcome screen shows 3.7.1.1. Open a second plugin window and confirm it responds to clicks.
2. On a disposable copy of a legacy face slider layer with mesh weights available, click **Upgrade to adaptive face**. Check that the other window stays at its original opacity and accepts clicks.
3. Repeat with **Recalibrate face**. Change panels and open a dropdown in the other window. Check the log for ImGui stack mismatches and discard the test copy.

## MCP compatibility in 3.7.1

1. Reload Forma, enable assistant editing and launch a fresh project through **AI Assistant setup**. Check both versions are 3.7.1 and schema 2 is compatible. Confirm `forma_preview` includes `tail`, `validateOnly` and the ±90° rotation range.
2. Record the current revision, layer count, pending state, temporary profile and undo availability. On a five-joint tail with sufficient margins, [validate a Shiba curl](CHAT.md#tail-controls). Validate separate −30°, 45° and 90° turns on the last joint. Compare the predicted angles. All recorded values should remain unchanged.
3. Check 91°, a masked control, a locked base translation and a non-tail 30° turn each return a specific error. Confirm a stale revision is rejected. Only run the following visual checks when ready for a temporary change.

## Tail shaping in 3.7

Use a spare layer. Record the initial tail, current profile and camera. Keep the saved Customize+ profile unchanged.

1. In **Sliders → Extras → Tail**, compare Shiba and Spitz from the side and behind. Shorten to 65% with thickness at 100%. Check the attachment, fur volume, tip and contact with clothing while idle and walking.
2. Try a later curl start, alternate directions, tip bend and all three movable curve handles. Reduce the limit to ±60° and check the warning and preset availability. Verify each drag undoes in one step.
3. Use **Direct** and **Points** to bend, then **Sculpt** to inflate and smooth. Mask the tip and confirm inherited rotations are blocked. Check the base stays pinned in **Precision**. Switch to **Custom** and back.
4. Compare a hidden layer, half strength and a restored draft. Save a Tail feature, mix it onto a fresh shape and check a Customize+ template export. Verify older drafts and unrelated areas.
5. Test a stock tail, a mod with a longer connected chain and a character without a tail. Compare the detected weighted endpoint with the visible mesh. Verify missing or branching hierarchies disable automatic propagation.
6. Refresh AI Assistant setup. With edit permission check joint limits, preview an available preset and request one correction on the same layer. Check a denied base translation and an over-limit rotation leave the document intact. Undo and end the preview.

## Release checks for 3.6

Use a disposable draft and keep a copy of the active collection. Record the initial camera, animation speed and Customize+ state. A refusal should leave them unchanged.

1. Enter GPose before starting the editor. Verify your own copy, then change the game target. Try a small edit, hover a lip and an eyelid at two zoom levels, freeze, unfreeze, then leave GPose. Verify the preview ends, your normal character is unchanged and the draft can be reopened. Repeat with camera tools active and check that Forma leaves their camera alone.
2. Open Face Studio. Compare textures on and off, test all four expressions and drag a feature. Only the drag should affect the game preview. Check Body Studio from both sides with clothing, hair, lighting and all poses.
3. Match a front and a side photo. Correct automatic points or place them manually. Exclude one area, reduce strength, try a layer, undo and verify stale captures are skipped.
4. Check paired joint limits and a masked muscle group. Generate three variations with a protected area, capture them, refine one and inspect the others.
5. Save two revisions of a profile and assign collections. Compare pictures and bars, export with history and import under a separate ID. Verify neither the original nor its photos changed.
6. Outside GPose, link a Closet look, test temporary fit and start a mesh inspection. Revert, then repeat while revoking permission or closing Closet. Verify original settings and no new Customize+ templates. Use only a disposable look for a deliberate Keep and undo test.
7. With both assistants off, confirm both plugins still work. With a paired client, test a one-correction limit, a fresh view after the edit, denied stale actions and manual-only Keep.

## Earlier regression checks

1. Open a previous draft. At normal and short window sizes, navigate through Guide, Reference, Studio and Designer. Switch all six modes and confirm that selection, history and camera persist.
2. Load two different front views. Auto-mark each face, correct the pupils and one edge by hand and review the change in span agreement. Try the suggested layer at low strength. Undo and compare with the original. Check a side view or obscured eyes by hand.
3. Enable textures on the body preview. Check the texture count, a mod with an unsupported material, the head and neck seam, lighting, background and every arm pose. Orbit and change clothing. Close the studio while it is loading.
4. Save two preferences and switch between them. Check controls with editing enabled. Ask for a small relative adjustment to an authorized layer. Verify A/B behavior, locked features, stale requests and undo. Close the editor and verify the images are gone.
5. Save a custom bone group, focus it and sculpt near its boundary with symmetry on and off. Test a rig with missing members. Save a compatible copy of a mismatched preset and confirm the original stays unchanged.
6. Start with Closet absent. Confirm the editor works. Install Closet, use `/forma closet` to enable pairing and try a linked look. Compare pinned views from two try-ons. Revert and confirm the original draft returns. Disable a permission during a request. Unload the other plugin during a preview and confirm recovery.
7. Only on a disposable collection and with explicit intent, Keep a linked look and undo it. Verify the worn preset, both dye channels, collection and draft. A saved preset revision change should require a new selection.

## Reference images

1. Open **Reference → Match a reference**. Use **Browse files** to select a local JPG. It should appear immediately on the left. Cancel a second selection and verify the first image remains.
2. Drop a PNG from Explorer onto the left image. Only its marks should clear. Dropping a file on the right must leave that image unchanged.
3. Capture a crop with **Win+Shift+S**. Try **Paste image**, then **Ctrl+V** with the comparison window focused. Typing in game must never trigger import.
4. Capture your character from the front. Mark both pupils and nostril edges in each image. Review suggestions and test on a new layer. Repeat in body mode with height and shoulder width.

## Body Studio in 2.3.1

Use a Miqo’te wearing a shared top. Inspect neck, face, knees and shoes from front, side and back. Look for a second silhouette or collar gap while rotating. Hide and restore a garment under **Parts**. The outfit in game must stay unchanged. Changing equipment or reopening the studio should restore all parts.

## Features from 1.7 through 2.3

1. Restore a draft. Test an older assistant layer before and after authorization. Protect the eyes and request a combined eye and nose change. Expect full rejection. Compare two allowed variants and undo the choice.
2. Allow only face views and automatic angles. Request all five face angles and the same nose view twice. Compare camera settings and `matchedLens`. Full-body access should remain blocked.
3. Compare cross-section widths in the same pose before and after a small edit. Inspect reported intersections in the studio. Measure eyelid movement during animation.
4. Open both studios. Change arm pose, lighting, background and perspective. Check the game character after closing. Repeat during an equipment change.
5. Load a local photo. Mark identical spans on both images. Test selection, strength and undo. Change the shape after capture and check whether recapture is required.
6. Isolate one eyelid and try to grab the other. Test all three new brushes with and without symmetry. Test a partial preset, its second version and blending with another shape. Check untouched areas and masks.

## Cammy and camera angles

1. Enable face, full-body and automatic angle permissions. Crop out the feet and request a `Current` body view. Expect no camera movement or image. Frame the whole character manually and retry. Expect an image.
2. Repeat using Cammy freecam under **Camera**. Only the manually framed current view should work. Stop freecam through Forma or Cammy.
3. Start with a very small character and request a side view. Move close enough to crop the feet and request a back view. Check orientation and space for ears and tail. Watch field of view, pitch and any distance correction. Compare angle, zoom, pitch and distance with the starting settings after each capture.
4. Find a position where the character stays cropped even after movement. Expect no image and a restored camera.
5. Drag during one move and zoom during another. Dragging should cancel movement and manual zoom should take priority. Revoke angle permission and verify manually framed current body views still work.

## Quick first test

1. **Prepare.** Stay outside GPose, loading screens and cutscenes. Leave room around your character. Record the initial appearance, active Customize+ profile and templates. Close other editing sessions. Existing plugins may stay installed.
2. **Load.** Register only `Forma.dll` from the private output folder as a development path. Verify one load in the Dalamud log. Open `/forma`. Stop at version warnings or another preview to protect profiles.
3. **Start.** Choose **Start live editing**. Appearance should stay unchanged. Check the skeleton, model count and available sliders under **Settings → Compatibility and performance**. After loading, expect a triangle count or anatomical picking in the footer.
4. **Edit.** Adjust hip width slightly in **Sliders**. Hold `Alt`, release it, press `Ctrl+Z` and then `Ctrl+Y`. Expect original, edited, original and edited.
5. **Shape directly.** Hover over a cheek or hip, drag slightly with `Ctrl` and press `Esc` mid-gesture. The previous value should return. Dragging empty space should control the game camera.
6. **Finish.** Run `/forma reset`. Check appearance, camera, motion and previously active Customize+ templates. Wait for any pending removal message to clear before unloading. Restoring the previous shape is the main acceptance criterion.

## Face selection and highlighting

1. Face the camera, ideally with the hairstyle and headgear present when the issue occurred. Open **Direct → Anatomy → Whole face**. Keep **Neighbors** at 3% for comparison.
2. Without scrolling, hover over both eyes, brows, nose bridge, nostril wings, cheeks, upper lip, lower lip and chin. Expect the correct control name. A large triangle across the face or a **Head** hit is a failure.
   Move from the bridge to each nostril wing. The whole nose outline should stay in place. Trace each lip and verify separate highlights. Check each upper lid, lower lid and iris separately. Repeat in Face Studio.
3. Disable symmetry and drag one cheek slightly. Use `Alt` and `Ctrl+Z` to check that the other side and whole head stay still. Repeat from an angle and with Smart Sculpting disabled.
4. Select only the nose in the diagram. Dragging over an eye must never move the nose. Choose **All areas** and verify body picking. Cycle overlapping targets with `Ctrl` + wheel, then move to another area.
5. Repeat in **Sculpt** with a small radius. Surface filters persist per mode. Return to **Direct** and finish with `/forma stop`.

## AI Assistant with Codex, Claude Code and Claude Desktop

Test each app separately using the extracted `Forma-3.6.0-dev.zip`. Record the automatic local check and each app's first successful request separately.

1. Choose **Start live editing** or **Restore draft**. Open **Settings → AI Assistant setup**. All permissions should start off. Selecting an app alone must leave permissions and app settings unchanged.
2. Enable only **Assistant · automatic previews this session**. Look for **LIVE + AI**. The local check should be clearly identified and create neither an image nor a layer.
3. Follow the table for each app. Under **Manual setup**, compare the copied folder path, example configuration and starter prompt with the [guide](CHAT.md).
4. Review project files and approve the Forma server. Send `forma_status` yourself. Verify the first client request indicator and compare the response with the session. Expect `forma_controls` to work and `forma_view` to fail without image access.
5. Request a small change to an available slider. Verify `forma_preview` creates exactly one `Assistant ·` layer. Wait for the preview and verify `forma_undo` restores the previous state. Repeat with **Undo** in the editor.
6. Edit manually after another preview. Chat undo must preserve the manual change. Requests using stale identifiers must fail.
7. Also enable image sharing. Click **Disconnect** once. All permissions should expire while the editor and layers remain open. Check revocation with **Stop** too. Restart live editing and confirm access stays off and saved Customize+ profiles are unchanged.

| Action | Expected result |
|---|---|
| **Open Codex** | A local desktop chat opens in the prepared project with an unsent prompt. Without the desktop app, the CLI opens if installed. |
| **Open Claude Code** | An interactive terminal opens in the prepared folder without sending a message. |
| **Install in Claude Desktop** | Only this explicit click may update existing configuration after backup. Preserve other settings and conflicting same-name entries. Fully quit and manually restart the app to verify. |

## Image sharing

1. Enable only **Share face on request**. Hover to check framing. Request a face view with `forma_view` and compare it with the game perspective.
2. Verify rejection of body views and edits. Enable **Also allow full character views** and test with the whole character visible.
3. Move the head to the edge of the frame. A clipped crop should return no image. Check revocation after disabling and on next startup.

## Detail and camera checks

In three-quarter and profile views, only the visible part of the far eye should highlight. Zoom until a joint is just outside the window. Visible skin should remain selectable.

1. Zoom toward the eyes using **Camera → Frame face**. Move slowly across eyelid, brow and nose bridge. Check smooth transitions at oblique angles and high zoom. Try 0% and 36% opacity under **Settings → Appearance**. Hit positions should stay unchanged.
2. Select the upper lip and set **Fine adjustment** to 0.2 mm. Step toward the camera twice, switch to the lower lip and step back once. Expect two separate undo steps. Check the opposite lip and mirroring.
3. Use **Save view**, switch to profile and select **Recall**. Check the saved perspective, then use **Normal camera** to restore the original.
4. Open **Face Studio**. Test all three light presets and the background. Only preview lighting should change. Drag a feature, check the game character and undo.

## Extended tests

| Case | Expected behavior and checks |
|---|---|
| Modes 1–6 | Preserve shape, camera and selection. Check shared history across modes. |
| Direct and Points | Pick clothing, face, forehead and hands. Cycle overlaps with `Ctrl` + wheel. Select two points using `Ctrl` + click in Points. |
| Precision | Lock each axis separately, move an arrow, rotate a ring and set a local value. Test both symmetry states. Select additional bones in the hierarchy where available. |
| Sculpt | Vary radius, hardness and strength. Test drag, inflate, shrink and smooth. Mask an area, brush across it and unmask. |
| Sliders and Custom | Favorite a slider, edit sides separately and reset one value. Combine only face sliders and a handle of your choice in Custom. |
| Input | Rebind shortcuts. Check for unwanted mode changes or game actions in chat, name fields, another window and with the UI hidden. |
| Layers | Create two layers, lock one and set the other to 50%. Test visibility, order, duplication and history. Keep the starting state read-only. |
| Gallery | Save a test shape with a local preview, create version 2 and load version 1. Try A/B, search, categories, tags, favorites, combining and blending. |
| Sharing | Paste a Forma code as a copy. Export a Customize+ template and paste a copy into Forma. Verify importing and copying preserve the active profile. |
| Direct template creation | Save a shape, then change a slider. Select the saved preset and **Create C+ template**. Cancel and check the unchanged list. Confirm with a new name and verify exactly one template with the saved values persists after restart. Check duplicate names, an open C+ editor and unchanged profiles. |
| Camera and head view | Check focus, zoom, front, profile, hat hiding, head view and restoration. Respect the default Brio or Ktisis lock. Test freeze and slow motion only without competing controls. |
| Draft and restart | Leave a small change for at least two seconds, run `/forma stop`, reopen and choose **Restore draft**. Avoid deliberate game crashes. |
| Zone or character change | Editing ends on natural transition. Each character has its own gallery. Background appearance requires an explicit wear rule. |
| Conflict | Only if a third-party temporary preview already exists, attempt startup. Expect a warning and cancellation with that preview preserved. Avoid concurrent writes. |
| Finish | Run `/forma reset` and unload after restoration. Verify `/forma` is unregistered. Check existing plugins, templates and activation states. |

## If a check fails

- **Preview blocked.** Read the startup message. Possible causes include another editor, mismatched libraries, disabled Customize+ or ambiguous character identity.
- **Anatomical picking.** Check model count, missing bindings and rest pose under compatibility. After a full character redraw select **Reload model**. Points and Sliders are alternatives.
- **Preview still visible.** Run `/forma reset` while logged in as your character. Wait for IPC if cleanup is pending. Never remove unfamiliar temporary entries by guesswork. Without a confirmed owned ID, the editor must preserve unknown previews.
- **Report a failure.** Record build ID, mode, region, exact action, expected and actual effects and relevant Forma log lines. Remove personal names, identifiers and mod paths before sharing.

In-game sign-off requires a successful live session, restoration of the original state and inspection of saved profiles.
