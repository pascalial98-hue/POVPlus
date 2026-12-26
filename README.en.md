# POV+ Enhanced

![POV+ Enhanced — first-person body visibility and camera preview](https://raw.githubusercontent.com/pascalial98-hue/POVPlus/main/docs/images/povplus-enhanced-preview-v2.png)

[中文 / English](README.md) · **English**

See your body and mount in first person, turn and lean naturally, and keep your head's shadow.

A community fork of [Tiraesias's POV+](https://github.com/TiraesiascenGraven/POVPlus) Beta for FFXIV CN / Dalamud. Current version **1.8.9.5**. Original attribution, Git history and the AGPL-3.0-or-later license are retained.

See [CN repository review notes](docs/CN_SUBMISSION.md), [standard build instructions](docs/BUILD.md) and [AI usage disclosure](docs/AI_USAGE.md) for submission details and the scope of AI-assisted development and artwork.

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

## Features

| Feature | Behavior |
| --- | --- |
| Cinematic third person | Enable **Cinematic third person** under `/pov` → General. The camera pans gently into turns and recenters as you straighten out or stop. This option is off by default. Adjust horizontal shift (5% of screen width by default) and recenter time (0.70 seconds). |
| Shoulder view while moving | Enable **Switch to shoulder view while moving** under `/pov` → General → Perspective switching. This option is off by default. Start moving in third person to enter shoulder view and stop to return. Manually selected shoulder view stays on. First person is unaffected. The mount option takes priority while riding if both are enabled. |
| Pause in combat | On by default under **Switch to shoulder view while moving**. If movement switched you to shoulder view, entering combat restores your previous third-person distance. Manual shoulder view stays active. Automatic switching resumes after combat. |
| GPose camera binding | Enable **Bind camera position in GPose** under `/pov` → General → Advanced. Select yourself to follow your posed character’s head or select another character to use the game camera. This option is off by default and saved with presets. |
| 3D framing and animated help | Select the camera in Framing and drag its axes to set side, height and distance. Hover over Body-relative view to compare a standing bow with a running lean. |
| Optional shoulder view | Enable shoulder view in the General page of /pov to cycle through third person, shoulder view and first person with the game's perspective toggle. Shoulder view is off by default. |
| Shoulder view on mount | Turn on Switch to shoulder view on mount under /pov → General → Perspective switching. This option is off by default. Mounting from first or third person switches to shoulder view. Dismounting restores your previous view unless you switched views manually during the ride. |
| Per-mount profiles | While mounted, change Framing, Motion or Flight in /pov → Mounted camera, or zoom with the wheel in shoulder view. POV+ saves the full setup for that mount and restores it the next time you ride it. Dismount to edit the shared settings for mounts you haven’t customized. Choose **Use shared** and confirm to remove the current mount’s profile. |
| Large mounts | For large mounts, move the camera up to 6 m to either side, 4 m down or 6 m up. Base distance now ranges from 0.25 to 20 m. Editing Z directly can extend the wheel range. The game’s zoom limit and nearby walls can still bring the camera closer. |
| Cinematic flight | Enable Cinematic flight under /pov → Mounted camera → Flight. It is off by default. The camera looks into turns and opens up the view below during dives. During glides, it adjusts to your field of view and zoom so it slows smoothly near the edge of the frame. Two white lines tilt with your mount around a fixed center dot. Choose Always visible, Only while moving, or Off. |
| Perspective transitions | Set one duration for all three views, with 1.20 seconds as the default. Enter from in front of the face and exit over the head. |
| Speed-based first-person FOV | Add up to 30° of FOV during Peloton, Jog, Sprint and fast mounted travel. The extra FOV scales with actual speed. |
| On-foot and mounted cameras | On-foot and mounted views remember their own zoom distance and have separate framing and zoom limits. Mounts also have adjustable tracking lag, recovery when stopping, and cornering sway. |
| Combat framing | On foot, set shoulder position, height and distance offsets for combat, with separate transition times for entering and leaving combat. |
| Speed-based zoom | Enable speed-based zoom separately on foot and on mounts. The camera pulls back slightly at cruising speed and farther as you accelerate, then returns to your chosen zoom when you stop. Pullback and return times are adjustable. |
| Shoulder free look | Hold the left mouse button to look around in either shoulder view. On release, the camera eases back while your character keeps moving in the original direction. Hold the right button to steer during the return. |
| Flight motion | Adjust camera sway, turn banking and weather sway. Gusts are strongest in level flight during gales, heavy rain and blizzards. |
| Glide speed effects | Under /pov → Mounted camera → Flight → Glide speed effects, adjust radial edge blur and vibration separately for each mount. Both scale with speed and default to 35%. Set either to 0% to turn it off. Blur may soften the game HUD at the edges. |
| Glide field of view | Use Mounted camera → Flight in /pov to enable glide FOV. Add up to 60° of field of view, with separate delays and transition times for starting and ending a glide. |
| Camera presets | Manage camera setups under /pov → Presets. Presets include viewpoint calibration, first-person settings, the on-foot camera and shared mount settings. Individual mount profiles stay on your device and survive preset imports and changes. Import JSON and export one preset or all of them. |
| First-use guide | A movable window, FFXIV character front/side diagrams, live viewpoint marker and three-axis fine adjustment. Save to apply; closing or cancelling discards draft offsets. |
| Head hiding and camera transitions | Hides the head as the camera approaches, and restores it only after the camera has moved away. Enabled by default for new configurations. |
| Complete head shadow, on by default | Excludes face, hair, headgear and related models from the main view while keeping their native shadow rendering. No duplicate actor is created. |
| Natural look limits | Separate horizontal, upward (up to 90°) and downward limits with gentle slowdown near the boundary. |
| Body-relative view, optional | The torso defines neutral view, look limits and leaning directions. Sustained forward lean pulls the moving camera down less. |
| Lean beyond the boundary | Continue moving the mouse at a limit to lean forward or sideways. Adjustable distance, sensitivity and extra angle; translation and rotation blend together. Holds when input stops, retracts with reverse input. |
| Direct mouse look, optional | Turn without holding RMB; hold LMB to look around without turning the character. Release the cursor with a customizable held or toggled key/chord. |
| Stationary-pose protection | Gamepad right-stick look, ordinary RMB and direct mouse look preserve sitting, dozing and similar looped poses. The left stick and movement keys still end the pose. |
| Head-animation weights | Independent 0–100% yaw, pitch and roll weights, separate from smoothing. |
| Close-up visibility | NearPlane defaults to 0.015 for new configurations and supports values down to 0.001; optional near-object visibility, selected hair/ear details and attenuation of nearby self-targeted effects. |
| Bilingual settings | New configurations use bilingual mode. Labels follow the Dalamud UI language, and hovering over a setting shows help in both languages. Change the language under General → Interface. |

Use `/pov toggle` to enable or disable the plugin. Ordinary settings save automatically; calibration offsets require **Save and finish**. Existing configurations are not interrupted with automatic onboarding, and their offsets and NearPlane remain unchanged. Head hiding and full head shadows default to on for new configurations. Existing choices, including language selections, are retained. You can turn full head shadows off. Near-object visibility, appearance details and self-effect attenuation default to off.

## Body-relative view

Add an independent, default-off Body-relative view and look limits option. The torso defines the neutral view: a 90° bow looks at the ground, while looking up 90° reaches the horizon. Look limits and leaning directions follow body posture.

While moving, sustained forward lean pulls the view down less. Torso yaw, roll and head tracking remain active. Full posture tracking returns when you stop.

Enable under `/pov → View & tracking → Body-relative view → Body-relative view and look limits`.

## Compatibility and limitations

- Latest validation baseline: **CN client `2026.11.25.0000.0000`, Dalamud API 15 (15.0.5.0), Windows x64 / .NET 10**. Starting with 1.6.0.1, the exact game-date restriction is removed, so ordinary updates are not rejected solely because their date changed. API requirements and existing native-interface checks remain. This does not guarantee compatibility with every future build; API or native-interface changes still require adaptation. **International clients remain unverified.**
- NearPlane 0.001 retains more close-up clothing but can make mist and other particles appear through terrain. This tradeoff remains configurable; increasing NearPlane can improve particle occlusion.
- Complete head shadows require the game's self-shadow option. This mode hides entire head-related models, so hair tips/ear accessories cannot be selectively retained; neck geometry belonging to the face model may also disappear. Unusual mods may use different model slots.
- Near-object visibility affects only the relevant distance-based visibility check, not every static map object, backface-culling case or unloaded resource.
- Pose protection recognizes fixed/looped game states; it does not promise to protect every short emote, cast, mount state or custom animation. Cursor hotkeys still reach the game, so avoid binding conflicts.
- During calibration, check the marker between the eyes from both the front and the side. Recalibrate after changing faces or using a mod that alters head proportions.

## Source and feedback

Buildable current source is in [`src/`](src), with offline regressions in [`tests/`](tests). This fork starts from source recovered from the author's published Beta binary, with subsequent modifications. The older upstream `SamplePlugin` folder is retained for historical reference only.

See the [bilingual build guide](docs/BUILD.md) and [changelog](CHANGELOG.md). Report problems in [this fork's Issues](https://github.com/pascalial98-hue/POVPlus/issues), including game/Dalamud/plugin versions, relevant options, reproduction steps and necessary logs. Remove personal information from logs first.

Thanks to **Tiraesias / TiraesiascenGraven**, and to the Hypostasis, Dalamud and FFXIVClientStructs projects used by the original plugin. See [NOTICE](NOTICE.md) and [LICENSE](LICENSE.md). This fork is independently maintained.
