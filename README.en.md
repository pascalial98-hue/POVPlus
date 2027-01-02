# POV+ Enhanced

![POV+ Enhanced — first-person body visibility and camera preview](https://raw.githubusercontent.com/pascalial98-hue/POVPlus/main/docs/images/povplus-enhanced-preview-v2.png)

[中文 / English](README.md) · **English**

See your body and mount in first person and tune your camera for travel, combat and flight.

A community fork of [Tiraesias's POV+](https://github.com/TiraesiascenGraven/POVPlus) Beta for FFXIV CN / Dalamud. Version **[2.1.6](https://github.com/pascalial98-hue/POVPlus/releases/tag/v2.1.6.0)**. Original attribution, Git history and the AGPL-3.0-or-later license are retained.

See [CN repository review notes](docs/CN_SUBMISSION.md), [standard build instructions](docs/BUILD.md) and [AI usage disclosure](docs/AI_USAGE.md) for submission details and the scope of AI-assisted development and artwork.

## Hybrid view and notifications

Open `/pov` and go to **General → Perspective switching**. The following options are off by default.

- Turn on **Hybrid view mode** to zoom between first and third person with the mouse wheel or gamepad. With **Add shoulder view to the cycle (enable shoulder view)** also on, zooming out from first person takes you into shoulder view, then into third person past the far shoulder limit. Zoom in to reverse the order. Zoom switches are silent. You can keep zooming and turning as the framing blends between shoulder and third-person views.

- With **Prevent accidental view changes while zooming** on, scroll twice in the same direction within 0.35 seconds. A normal zoom step counts as the first scroll. On a gamepad, keep zooming in the same direction for 0.3 seconds after reaching the limit. The perspective button still works immediately.

- With hybrid and shoulder views enabled, turn on **Stop at shoulder view when zooming in** to pause at the closest shoulder distance. To enter first person, pause scrolling for more than 0.35 seconds, then zoom in again. On a gamepad, center the stick or release the zoom button before zooming in again. The zoom guard still applies if enabled.

- Enable **Show view changes** independently to briefly display the new view at the top of the screen after each switch. This setting applies across all presets.

## Installation

1. Open Dalamud Settings → **Experimental** → **Custom Plugin Repositories**. Add, enable and save:

   ```text
   https://raw.githubusercontent.com/pascalial98-hue/POVPlus/main/repo.json
   ```

2. Refresh the plugin installer, search for **POV+ Enhanced**, and install it. Future updates use the same installer; the testing channel is not required.
3. In Character Configuration → Control Settings → General, set **1st Person Camera Auto Adjustment** to **Never**.
4. On first use, calibration opens automatically in third person. Use the front/side character diagrams to align the cyan viewpoint marker with the surface of the nose bridge between the eyes. Save, then enter first person with the normal game controls.
5. Reopen **Viewpoint calibration** on the General page of `/pov` anytime during normal gameplay, outside combat.

**Migrating from upstream or a personal test build:** back up your `PovPlus` configuration, disable the old plugin, and remove its development-plugin entry if present. Disable the original POV+ custom repository before installing this fork. The internal name remains `PovPlus` to preserve settings. Do not load two copies at once; deleting your configuration is normally unnecessary.

Manual packages are available in [Releases](https://github.com/pascalial98-hue/POVPlus/releases/latest). The custom repository is recommended for normal installation. `PovPlus.Enhanced.zip` in the repository root is the current installer package; the other old ZIPs and `SamplePlugin` are inherited upstream files, not current fork releases.

## Immersive Camera

- Open `/pov` and select **Immersive Camera** in the main navigation (**Immersive** in narrow windows). Enable standard third person and on-foot shoulder view independently. Both are off by default. Use `/pov immersive on` or `/pov immersive off` to change both at once.

- The camera rises and falls with your character’s stride and settles when you stop. Gentle pitch and roll affect only the rendered view, leaving your heading and field of view unchanged. The effect pauses while mounted.

- **Gentle**, **Natural** and **Strong** each remember separate strengths for the two views. You can reduce motion while turning the camera, in combat, or both. Turn off **Layer skill camera feedback** to keep footsteps, jumps and landings while disabling motion from both auto-attacks and PvE skills.

- If you use the legacy third-person viewpoint binding, it takes priority in standard third person. Disable that binding to try Immersive Camera.

## Camera studio

1. Open /pov and choose First person, Third person, On-foot camera or Mounted camera. To find a setting, click the magnifier or press Ctrl+K in the window. Choose the Large mounts or Combat zoom shortcut.

2. Under either shoulder camera, open Framing → External view. Drag the camera to adjust side and height. Click it to reveal the axes and drag Z to change distance. The inset shows the shot as you edit. Drag empty space to orbit or double-click to reset. In Camera view, drag the crosshair to fine-tune framing.

3. The preview runs a 12-second example using your settings. Motion accelerates, turns and stops. Flight climbs and descends. Glide simulates gliding from 1 to 6 seconds. Drag the timeline to pause. Select Before to compare with the settings you had when you opened the section. Your edits stay in place.

4. Third-person and shoulder previews use game camera measurements when available and sample values otherwise. The first-person diagram shows eye position and field of view from the side. Models and paths are illustrative. Check gear, obstructions and camera collision in game.

5. Star a slider, then open Live tuning → Favorites to adjust it while watching the game. Use Back to studio to return to the studio. In narrow windows, the preview button switches between controls and preview.

## Features

| Feature | Behavior |
| --- | --- |
| First person | Look down to see your body, outfit and mount. New configurations hide your head as the camera approaches, retain its shadow and restore the head as the camera moves away. |
| Controls & lean | Set separate yaw, upward and downward limits, with up to 90° of upward travel and optional soft braking. Keep dragging at a limit to lean forward or sideways. Adjust distance, sensitivity and extra rotation. Stop to hold the lean or reverse to retract. |
| Direct mouse look | Enable First person → Controls & lean → Direct mouse look. By default, choose whether to hold or tap the hotkey to release the cursor. Turn off Start with mouse look on to enter first person with a free cursor every time. Press the same hotkey to toggle mouse look. |
| Mouse and gamepad | With mouse look active, hold the left button to look around. Right-drag, right-stick look and direct mouse look preserve sitting and dozing. Movement keys and the left stick still end the pose. |
| Viewpoint and follow | Under First person → Viewpoint → View, add up to 30° of field of view during Peloton, Jog, Sprint or fast mounted travel. The increase scales with speed. Under Follow, adjust yaw, pitch and roll weights and smoothing independently. |
| Third person | Enable Cinematic third person on the Third person tab to pan into turns and recenter when you straighten out or stop. It starts off, with a default shift of 5% of screen width and a return time of 0.70 seconds. As you zoom out, cinematic panning and Immersive Camera movement, pitch and roll ease off. Both effects keep their full strength up to 6 m, then taper to about 50% at 11 m and 11% at 20 m. Shoulder view is unchanged. |
| Perspective switching | Under General → Perspective switching, turn on **Add shoulder view to the cycle (enable shoulder view)**. From first person, press the perspective key once for third person and again for shoulder view. Automatic switching on mount works independently. All three transitions share one duration, initially 1.20 seconds. The camera approaches from in front of the face and exits over the head. |
| Movement switching | Under General → Perspective switching, enable Switch to shoulder view while moving. Start moving in third person to enter shoulder view and stop to return. Manual shoulder view and first person are unaffected. Pause in combat is on by default and restores the previous third-person distance when combat starts. |
| Mount switching | Under General → Perspective switching, enable Switch to shoulder view on mount to switch from first or third person. Select Switch only from third person to keep first person when mounting. This rule takes priority over movement switching. Dismounting restores the previous view unless you switched manually. |
| Mounting distance | Under Switch to shoulder view on mount, enable Inherit third-person distance to keep your zoom within the wheel limits when mounting automatically switches you from third person. Scrolling then leaves the saved mount settings intact. Edit the base distance or switch profiles to stop inheriting. |
| Dismount distance | Keep shoulder distance on dismount is a separate option under the same switch, off by default. If you entered shoulder view automatically from third person and adjusted zoom with the wheel, dismounting carries that base distance back to third person. Speed, flight and collision adjustments are excluded. Switching views manually cancels the transfer. |
| Shoulder movement | On-foot and mounted cameras remember separate zoom distances, wheel limits and tracking lag. Both can pull back with speed, with independent pullback and return times. Mounts also support stop recovery and turn inertia. |
| Combat and free look | On-foot camera → Combat adds side, height and distance offsets with separate entry and exit times. In either shoulder view, hold the left mouse button to look around. The camera recenters on release by default. |
| Mounted stabilization | Under **Mounted camera → Motion → Tracking & recovery**, adjust **Mounted vertical stabilization** for rider bounce and **Mounted lateral stabilization** for side-to-side sway. Both range from 0% to 100% and default to 0% (off). Select **This mount** in the top bar first to adjust just one mount. |
| Mounted free look | Under Mounted camera → Motion → Free look, turn off Recenter after left drag to keep the camera where you left it while continuing in your original direction. Hold the right button to steer again. This applies to all mounts. |
| Mount profiles | While riding, choose This mount or Shared at the top of Mounted camera to set where framing, motion, flight and wheel zoom edits are saved. Shared editing preserves custom profiles. It stays active across area changes on the same mount and ends when you change mounts or dismount. To remove the current mount’s profile, select Delete custom and confirm. |
| Large mounts | Move up to 6 m left or right, 4 m down or 6 m up. Mounted base distance ranges from 0.25 to 20 m. Editing Z can extend wheel limits. Game zoom limits and wall collisions still apply. |
| Cinematic flight | Enable Mounted camera → Flight → Cinematic to look into turns and leave room below during dives. In Camera view, drag the gold line to place the rider in level flight and the blue handles to adjust lead room. The reticle banks with your mount and can show always, only while moving or never. |
| Sway & bank | Adjust flight sway, banking and weather response. Gusts in gales, heavy rain and blizzards are easiest to see in level flight. |
| Glide | Under Mounted camera → Flight → Glide, adjust radial edge blur and vibration independently. Both scale with speed and default to 35%. Set either to 0% to disable it. Blur follows your flight path and may soften the HUD at screen edges. Lower the blur strength if your frame rate drops. Optional glide FOV adds up to 60° with separate entry and exit delays and transition times. |
| Presets | Use the bookmark in the top bar to manage presets. Import JSON or export one preset or all of them. Presets include calibration, first-person and third-person options, on-foot and shared mounted settings. Switching or importing presets preserves individual mount profiles. |
| GPose | In General → Advanced, enable Bind camera position in GPose. Select yourself to follow your posed character’s head or another character to use the game camera. This option starts off and is saved with presets. |
| Language | New configurations use bilingual mode. Labels follow the Dalamud UI language, and hovering reveals bilingual help. Change the language under General → Interface. |

Use `/pov toggle` to enable or disable the plugin. Ordinary settings save automatically. Choose **Save and finish** to save calibration offsets. Existing configurations are not interrupted with automatic onboarding, and their offsets and NearPlane remain unchanged. Head hiding and full head shadows default to on for new configurations. Existing choices, including language selections, are retained. You can turn full head shadows off. Near-object visibility, appearance details and self-effect attenuation default to off.

## Body-relative view

Enable Body-relative view and look limits under First person → Follow → Body-relative view. It starts off. With a 90° bow, looking straight ahead points at the ground. Looking up 90° reaches the horizon. Movement reduces the effect of sustained forward lean. Full tracking returns when you stop.

## Compatibility and limitations

- Latest validation baseline: **CN client `2026.11.25.0000.0000`, Dalamud API 15 (15.0.5.0), Windows x64 / .NET 10**. Starting with 1.6.0.1, the exact game-date restriction is removed, so ordinary updates are not rejected solely because their date changed. API requirements and existing native-interface checks remain. This does not guarantee compatibility with every future build; API or native-interface changes still require adaptation. **International clients remain unverified.**
- NearPlane 0.001 retains more close-up clothing but can make mist and other particles appear through terrain. This tradeoff remains configurable; increasing NearPlane can improve particle occlusion.
- Complete head shadows require the game's self-shadow option. This mode hides entire head-related models, so hair tips/ear accessories cannot be selectively retained; neck geometry belonging to the face model may also disappear. Unusual mods may use different model slots.
- Near-object visibility affects only the relevant distance-based visibility check, not every static map object, backface-culling case or unloaded resource.
- Pose protection recognizes fixed/looped game states; it does not promise to protect every short emote, cast, mount state or custom animation. Cursor hotkeys still reach the game, so avoid binding conflicts.
- During calibration, check the marker between the eyes from both the front and the side. Recalibrate after changing faces or using a mod that alters head proportions.

## Source and feedback

Thanks to @sloyth for the original Immersive Camera implementation and tests in [PR #2](https://github.com/pascalial98-hue/POVPlus/pull/2). POV+ built on that work with more pronounced camera bob, visual pitch and roll, a dedicated settings page, and updates to auto-attack feedback and older preset handling.

Buildable current source is in [`src/`](src), with offline regressions in [`tests/`](tests). This fork starts from source recovered from the author's published Beta binary, with subsequent modifications. The older upstream `SamplePlugin` folder is retained for historical reference only.

See the [bilingual build guide](docs/BUILD.md) and [changelog](CHANGELOG.md). Report problems in [this fork's Issues](https://github.com/pascalial98-hue/POVPlus/issues), including game/Dalamud/plugin versions, relevant options, reproduction steps and necessary logs. Remove personal information from logs first.

Thanks to **Tiraesias / TiraesiascenGraven**, and to the Hypostasis, Dalamud and FFXIVClientStructs projects used by the original plugin. See [NOTICE](NOTICE.md) and [LICENSE](LICENSE.md). This fork is independently maintained.
