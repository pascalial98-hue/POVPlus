# POV+ Enhanced

![POV+ Enhanced](https://raw.githubusercontent.com/pascalial98-hue/POVPlus/main/docs/images/povplus-enhanced-preview-v2.png)

**中文 / English · 1.8.9.5** · [English only](README.en.md)

基于 Tiraesias 的 POV+ Beta 制作的国服第一人称增强分支。<br>
An immersive first-person camera for FFXIV CN, built on Tiraesias's POV+ Beta.

低头看见自己的身体和衣服，自然地观察、探头，并把视点调整到适合自己角色的位置。<br>
Look down to see your body and clothes, look around naturally, and adjust the viewpoint to your own character.

当前面向国服 / Dalamud API 15。最近编译基线：国服 2026.11.25.0000.0000 / Dalamud 15.0.5.0。国际服尚未验证。<br>
CURRENT TARGET: Chinese client, Dalamud API 15. Latest build baseline: CN 2026.11.25.0000.0000 / Dalamud 15.0.5.0. International clients have not been verified.

## 功能 / Features

- 在 `/pov` → 通用 中开启「第三人称电影镜头」（默认关闭）。普通第三人称下，镜头向转弯方向轻移，直行或停步后平滑回中。横移幅度和回中时间可调，默认分别为画面宽度的 5% 和 0.70 秒。<br>
  Enable **Cinematic third person** under `/pov` → General. The camera pans gently into turns and recenters as you straighten out or stop. This option is off by default. Adjust horizontal shift (5% of screen width by default) and recenter time (0.70 seconds).

- 在 `/pov` → 通用 → 视角切换 中开启「移动时自动切换到越肩」（默认关闭）。从第三人称起步时自动切入越肩，停稳后回到第三人称。手动选择的越肩会保留，第一人称不受影响。两项自动切换同时开启时，骑乘期间以坐骑设置为准。<br>
  Enable **Switch to shoulder view while moving** under `/pov` → General → Perspective switching. This option is off by default. Start moving in third person to enter shoulder view and stop to return. Manually selected shoulder view stays on. First person is unaffected. The mount option takes priority while riding if both are enabled.

- 「移动时自动切换到越肩」下的「战斗时不生效」默认开启。进战时，自动切入的越肩会平滑回到原来的第三人称距离，手动选择的越肩会保留。脱战后恢复自动切换。<br>
  **Pause in combat** is on by default. If movement switched you to shoulder view, entering combat restores your previous third-person distance. Manual shoulder view stays active. Automatic switching resumes after combat.

- 在 `/pov` → 通用 → 高级 中开启「集体动作（GPose）中启用视点绑定」。选中自己时，视点跟随拍照角色的头部。选中其他角色时，使用游戏原生镜头。此开关默认关闭，随预设保存。<br>
  Enable **Bind camera position in GPose** under `/pov` → General → Advanced. Select yourself to follow your posed character’s head or select another character to use the game camera. This option is off by default and saved with presets.

- 在 /pov → 通用 → 视角切换 中开启「上坐骑时自动切换到越肩」（默认关闭）。从第一人称或普通第三人称上坐骑时切到越肩，下坐骑时回到原视角。骑乘中手动切换过视角，就保留最后的选择。<br>
  Turn on Switch to shoulder view on mount under /pov → General → Perspective switching. This option is off by default. Mounting from first or third person switches to shoulder view. Dismounting restores your previous view unless you switched views manually during the ride.

- 骑上坐骑后，在 /pov → 骑乘越肩 调整构图、运动、飞行或滚轮距离，整套设置会自动保存给这只坐骑。再次骑上时自动恢复。下坐骑后可编辑共用设置，未单独调整过的坐骑会沿用它。点击「恢复共用」并确认，可删除当前坐骑的专属设置。<br>
  While mounted, change Framing, Motion or Flight in /pov → Mounted camera, or zoom with the wheel in shoulder view. POV+ saves the full setup for that mount and restores it the next time you ride it. Dismount to edit the shared settings for mounts you haven’t customized. Choose **Use shared** and confirm to remove the current mount’s profile.

- 大型坐骑挡住画面时，可将肩位向左或向右移最多 6 米，高度向下调 4 米或向上调 6 米，基础距离可调 0.25–20 米。直接调整 Z 可扩展滚轮范围。游戏距离上限和墙体碰撞仍会限制实际距离。<br>
  For large mounts, move the camera up to 6 m to either side, 4 m down or 6 m up. Base distance now ranges from 0.25 to 20 m. Editing Z directly can extend the wheel range. The game’s zoom limit and nearby walls can still bring the camera closer.

- 在 /pov → 骑乘越肩 → 飞行 中开启「飞行电影镜头」（默认关闭）。镜头会提前看向弯道，俯冲时留出下方视野。滑翔时，镜头会根据视场角和距离调整移动幅度，在接近留白边界时平滑减速。准星的白点固定在画面中心，两侧短线随坐骑侧倾。可选始终显示、仅移动时显示或关闭。<br>
  Enable Cinematic flight under /pov → Mounted camera → Flight. It is off by default. The camera looks into turns and opens up the view below during dives. During glides, it adjusts to your field of view and zoom so it slows smoothly near the edge of the frame. Two white lines tilt with your mount around a fixed center dot. Choose Always visible, Only while moving, or Off.

- 在「构图」页点选相机，拖动三轴调整步行或骑乘越肩的位置。在「视点与跟随」悬停「身体姿态」，可以对照弯腰和跑动时的镜头朝向。<br>
  Select the camera in Framing and drag its axes to position your on-foot or mounted shoulder camera. Hover over Body-relative view in View & tracking to compare camera direction when bowing and running.

- 第一人称下可看到自己当前骑乘的坐骑。<br>
  See your own mount while riding in first person.

- 在 /pov 的「通用」页可以为第三人称、越肩和第一人称设定同一个切换时长。进入第一人称时镜头绕到脸前，退出时先越过头顶再向后移动。<br>
  Set one transition duration for third person, shoulder view and first person in the General page of /pov. The camera comes around to the face on entry and rises over the head on exit.

- 在「视点与跟随 → 画面」可设置加速时的额外视场角。速行、慢跑增益、冲刺和快速骑乘时随实际速度拉宽。<br>
  In View & tracking → View, set the extra field of view for Peloton, Jog, Sprint and fast mounted travel. It scales with actual speed.

- 步行和骑乘越肩均支持左键自由观察。松开左键后，镜头平滑回位，人物沿原方向继续移动。回位途中可按右键接管方向。<br>
  Hold the left mouse button to look around in either shoulder view. On release, the camera eases back while your character keeps moving in the original direction. Hold the right button to steer during the return.

- 速度拉远新增独立的拉远和收回过渡时间，步行和骑乘各自保存，也可随镜头预设导入导出。<br>
  Speed-based zoom now has independent pullback and return times for on-foot and mounted cameras. Both settings are saved in camera presets and included in JSON import and export.

- 在 /pov 的「预设」页管理多套镜头设置。预设包含视点校准、第一人称、步行越肩和骑乘共用设置。坐骑专属设置单独保存在本机，应用或导入预设时会保留。支持导入 JSON，以及导出单套或全部预设。<br>
  Manage camera setups under /pov → Presets. Presets include viewpoint calibration, first-person settings, the on-foot camera and shared mount settings. Individual mount profiles stay on your device and survive preset imports and changes. Import JSON and export one preset or all of them.

- 在 /pov → 骑乘越肩 → 飞行 →「滑翔速度感」中，可分别调整边缘径向模糊和滑翔微震。两项默认均为 35%，设为 0% 可单独关闭。效果随速度增强，设置按坐骑保存。模糊可能使屏幕边缘的游戏界面略微变软。<br>
  Under /pov → Mounted camera → Flight → Glide speed effects, adjust radial edge blur and vibration separately for each mount. Both scale with speed and default to 35%. Set either to 0% to turn it off. Blur may soften the game HUD at the edges.

- 在 /pov 的「骑乘越肩 → 飞行」中，可开启滑翔广角。额外视场角可调 0–60°，也可分别调整进出滑翔的延迟与过渡时间。<br>
  Use Mounted camera → Flight in /pov to enable glide FOV. Add up to 60° of field of view, with separate delays and transition times for starting and ending a glide.

- 在 /pov 的「通用」页开启越肩后，用游戏原有的视角切换键依次切换第三人称、越肩和第一人称。越肩默认关闭。<br>
  Enable shoulder view in the General page of /pov to cycle through third person, shoulder view and first person with the game's perspective toggle. Shoulder view is off by default.

- 步行和骑乘分别记住滚轮距离，可独立调整肩位和缩放范围。骑乘时还可调整跟随滞后、停步回正和转弯惯性。<br>
  On-foot and mounted views remember their own zoom distance and have separate framing and zoom limits. Mounts also have adjustable tracking lag, recovery when stopping, and cornering sway.

- 步行越肩可单独设置战斗肩位、高度和距离，并分别调整进战、脱战的过渡时间。<br>
  On foot, set shoulder position, height and distance offsets for combat, with separate transition times for entering and leaving combat.

- 步行和骑乘可分别开启随速度拉远。常速移动时只稍微拉远，加速后变化更明显，停稳后回到滚轮选定的距离。<br>
  Enable speed-based zoom separately on foot and on mounts. The camera pulls back slightly at cruising speed and farther as you accelerate, then returns to your chosen zoom when you stop.

- 飞行坐骑可调镜头晃动、转弯侧倾和天气晃动。强风、暴雨和暴雪的阵风晃动在平飞时最明显。<br>
  Adjust camera sway, turn banking and weather sway on flying mounts. Gusts are strongest in level flight during gales, heavy rain and blizzards.

- 第一人称显示身体，默认隐藏自己的头部并保留完整头影；镜头接近头部后才隐藏，切回第三人称、离开头部后再恢复。<br>
  Visible body in first person. Head hiding and full head shadows are enabled by default; the head disappears as the camera approaches and returns after it moves away.

- 左右、抬头、低头范围分别可调，接近边界时柔和减速。<br>
  Adjustable horizontal and vertical look limits, with gentle slowdown near the edge.

- 顶到转头限位后继续拖动可前伸或侧伸；距离、灵敏度与额外转角可调，停止输入保持，反向拖动收回。<br>
  Lean forward or sideways by continuing to move the mouse at a look limit. Distance, sensitivity and extra viewing angle are adjustable. Lean holds when input stops and retracts with reverse input.

- 可选鼠标直控。按住左键自由观察，不带动人物转身；自定义按住或按下切换的快捷键呼出鼠标。<br>
  Optional direct mouse look. Hold the left mouse button to look around without turning your character; use a configurable held or toggled shortcut to release the cursor.

- 手柄右摇杆、普通右键和鼠标直控转镜头均保护坐下、躺下等固定循环动作；左摇杆和移动键仍可正常结束动作。<br>
  Gamepad right-stick look, ordinary right-drag and direct mouse look preserve sitting, dozing and similar fixed/looped poses. The left stick and movement keys still end the pose normally.

- 首次使用提供正侧面图示、实时视点标记和微调引导；正常场景、非战斗状态下，可从 /pov 的「通用」页重新进入。<br>
  First-use calibration with front/side diagrams, a live viewpoint marker and fine adjustment. Reopen it from /pov anytime outside combat during normal gameplay.

- 左右、上下、侧倾分别设置跟随关联度；另有可选近物体保留和近处自身特效减弱。<br>
  Independent yaw, pitch and roll follow weights, plus optional nearby object visibility and attenuation of close self-effects.

- 新配置默认中英对照。界面随 Dalamud 语言显示中文或英文，悬停设置可查看双语说明。可在「通用 → 界面」切换语言。<br>
  New configurations use bilingual mode. Labels follow the Dalamud UI language, and hovering over a setting shows help in both languages. Change the language under General → Interface.

### 身体姿态视角 / Body-relative view

“视角与限位跟随身体姿态”可独立开启，默认关闭。以躯干作为正视基准，弯腰 90° 时正视地面，抬头 90° 可看向前方；转头范围和探头方向随身体姿态变化。<br>
Add an independent, default-off Body-relative view and look limits option. The torso defines the neutral view: a 90° bow looks at the ground, while looking up 90° reaches the horizon. Look limits and leaning directions follow body posture.

移动时减弱持续前倾造成的低头，保留躯干转向、侧倾和头部跟随。停下后恢复完整姿态跟随。<br>
While moving, sustained forward lean pulls the view down less. Torso yaw, roll and head tracking remain active. Full posture tracking returns when you stop.

开启位置：`/pov → 视点与跟随 → 身体姿态 → 视角与限位跟随身体姿态`。<br>
Enable under `/pov → View & tracking → Body-relative view → Body-relative view and look limits`.

## 安装 / Installation

需要启用了 Dalamud 的 XIVLauncherCN。<br>
Requires XIVLauncherCN with Dalamud enabled.

1. 输入 /xlsettings，进入“实验性 → 自定义插件仓库”。<br>
   Open /xlsettings → Experimental → Custom Plugin Repositories.

2. 添加以下地址，勾选启用并保存：<br>
   Add and enable this repository, then save:

   <https://raw.githubusercontent.com/pascalial98-hue/POVPlus/main/repo.json>

3. 输入 /xlplugins，刷新列表，搜索并安装 POV+ Enhanced。<br>
   Open /xlplugins, refresh, and install POV+ Enhanced.

4. 在“角色设置 → 操作设置 → 常规”中，将“第一人称视角自动调整”设为“从不 / Never”。<br>
   In Character Configuration → Control Settings → General, set 1st Person Camera Auto Adjustment to Never.

5. 按首次引导，将青色视点标记调到两眼之间的鼻梁表面；从正面和侧面各确认一次，保存后用游戏原有方式进入第一人称。<br>
   Follow the calibration guide: align the cyan marker to the surface of the nose bridge between the eyes, checking from both front and side. Save, then enter first person with the normal game controls.

/pov 打开设置；/pov toggle 切换启用状态。<br>
/pov opens settings. /pov toggle enables or disables the plugin.

已经添加本仓库的用户直接在安装器更新即可，已有设置保留。从原版或开发测试版迁移时，先停用旧插件及旧仓库/开发入口，保留 PovPlus 配置，不要同时加载两份。<br>
Already using this repository? Update through the installer; your settings are retained. If switching from the original POV+ or a development build, disable that copy and its old repository/development entry first. Keep your PovPlus configuration; do not load two copies together.

## 说明 / Notes

- 新配置 NearPlane 默认 0.015，旧值保留，仍可手动设置 0.001。过低时，水雾等粒子可能透过地形显示。<br>
  New configurations default to NearPlane 0.015. Existing values are retained; 0.001 remains available. Very low values can cause mist/particles to show through terrain.

- 新配置默认开启隐藏头部与完整头影，已有配置保留手动选择。完整头影可在设置中关闭。请在游戏中开启自身阴影。主画面整块隐藏对应头部模型，属于脸部模型的部分颈部也可能被隐藏。近物体保留、发梢/耳部细节及自身特效减弱仍默认关闭。<br>
  Head hiding and full head shadows default to on for new configurations; saved choices are retained. You can turn full head shadows off in the plugin settings. Enable your own character shadows in the game; complete head-related models are hidden in the main view, including neck geometry belonging to the face model. Near-object visibility, hair/ear details and self-effect attenuation still default to off.

- 服装、脸型和动作模组会影响遮挡及对齐。插件沿用角色现有动作，不另附第一人称动作套组；预览中的外观模组不包含在插件中。<br>
  Outfit, face and animation mods can affect clipping and alignment. The plugin uses your character's existing animations; it does not supply a separate first-person animation set. The cosmetic mods shown in the preview are not included.

- 固定姿势保护覆盖相应循环状态，不保证每个动作都适用；近物体保留也不覆盖所有地图静态模型或尚未加载的物体。<br>
  Fixed-pose protection covers the relevant looped game states, not every emote or custom animation. Near-object visibility does not cover every static map model or unloaded object.

- 校准时请从正面和侧面确认标记位于两眼之间。更换脸型或使用改变头部比例的模组后，可重新校准视点。<br>
  During calibration, check the marker between the eyes from both the front and the side. Recalibrate after changing faces or using a mod that alters head proportions.

## 署名与源码 / Credits & Source

原项目：Tiraesias / TiraesiascenGraven<br>
Original POV+: Tiraesias / TiraesiascenGraven

<https://github.com/TiraesiascenGraven/POVPlus>

增强分支：Pascalial / pascalial98-hue<br>
Enhanced fork: Pascalial / pascalial98-hue

<https://github.com/pascalial98-hue/POVPlus>

分支以原作者公开的 Beta 二进制恢复源码为基线。保留原署名及 AGPL-3.0-or-later 许可，发布包附完整对应源码和构建说明。感谢 Dalamud、FFXIVClientStructs 与 Hypostasis 项目。<br>
The fork's source baseline was recovered from the author's public Beta binary. Original attribution and the AGPL-3.0-or-later license are retained. Full corresponding source and build instructions are included with releases. Thanks to the Dalamud, FFXIVClientStructs and Hypostasis projects.

下载及更新记录：https://github.com/pascalial98-hue/POVPlus/releases/latest<br>
Downloads and changelog: https://github.com/pascalial98-hue/POVPlus/releases/latest

问题反馈：https://github.com/pascalial98-hue/POVPlus/issues<br>
Bug reports: https://github.com/pascalial98-hue/POVPlus/issues

反馈时请附插件、游戏及 Dalamud 版本，相关设置和复现步骤。<br>
Please include plugin, game and Dalamud versions, relevant settings and reproduction steps.

## 开发 / Development

国服主库构建与首次审核材料见 [CN_SUBMISSION.md](docs/CN_SUBMISSION.md)，AI 辅助开发及图像使用说明见 [AI_USAGE.md](docs/AI_USAGE.md)。<br>
See [CN_SUBMISSION.md](docs/CN_SUBMISSION.md) for CN repository build/review notes and [AI_USAGE.md](docs/AI_USAGE.md) for AI-assisted development and artwork disclosure.

当前可构建源码在 [`src/`](src)，离线回归在 [`tests/`](tests)。参阅[构建说明](docs/BUILD.md)、[更新记录](CHANGELOG.md)及[验证记录](docs/VALIDATION.md)。<br>
Buildable source is in [`src/`](src), with offline regressions in [`tests/`](tests). See the [build guide](docs/BUILD.md), [changelog](CHANGELOG.md) and [validation record](docs/VALIDATION.md).

根目录 `PovPlus.Enhanced.zip` 为当前安装包；其他旧 ZIP 和 `SamplePlugin` 保留自上游，非本分支当前发布内容。<br>
The root `PovPlus.Enhanced.zip` is the current installer package. Other old ZIPs and `SamplePlugin` are inherited upstream files, not current fork releases.

本分支保留原署名、Git 历史及 AGPL-3.0-or-later 许可。参阅 [NOTICE](NOTICE.md) 和 [LICENSE](LICENSE.md)。<br>
Original attribution, Git history and the AGPL-3.0-or-later license are retained. See [NOTICE](NOTICE.md) and [LICENSE](LICENSE.md).
