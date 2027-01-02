# POV+ Enhanced

![POV+ Enhanced](https://raw.githubusercontent.com/pascalial98-hue/POVPlus/main/docs/images/povplus-enhanced-preview-v2.png)

**中文 / English · [2.1.6](https://github.com/pascalial98-hue/POVPlus/releases/tag/v2.1.6.0)** · [English only](README.en.md)

基于 Tiraesias 的 POV+ Beta 制作的国服镜头插件。低头看见自己的身体和坐骑，分别为步行、战斗和飞行调整镜头。<br>
A camera plugin for FFXIV CN based on Tiraesias’s POV+ Beta. See your body and mount in first person and tune your camera for travel, combat and flight.

适用于国服和 Dalamud API 15。编译基线为国服 2026.11.25.0000.0000 和 Dalamud 15.0.5.0。国际服尚未验证。<br>
For FFXIV CN and Dalamud API 15. Build baseline CN 2026.11.25.0000.0000 and Dalamud 15.0.5.0. International clients remain unverified.

## 混合视角与提示 / Hybrid view and notifications

输入 `/pov`，打开「通用 → 视角切换」。以下选项默认关闭。<br>
Open `/pov` and go to **General → Perspective switching**. The following options are off by default.

- 开启「混合视角模式」，用鼠标滚轮或手柄缩放即可在第一人称和第三人称之间切换。再开启「将越肩视角加入视角切换循环（启用越肩视角）」，从第一人称拉远会先进入越肩，超过越肩最远距离后切到第三人称。拉近时顺序相反。缩放切换时没有提示音，越肩和第三人称之间会平滑调整构图，期间仍可缩放和转动镜头。<br>
  Turn on **Hybrid view mode** to zoom between first and third person with the mouse wheel or gamepad. With **Add shoulder view to the cycle (enable shoulder view)** also on, zooming out from first person takes you into shoulder view, then into third person past the far shoulder limit. Zoom in to reverse the order. Zoom switches are silent. You can keep zooming and turning as the framing blends between shoulder and third-person views.

- 开启「缩放切换防误触」后，滚轮需在 0.35 秒内同向滚动两次，正常缩放也算第一次。手柄需在到达边界后继续同向缩放 0.3 秒。手动按视角切换键仍会立即切换。<br>
  With **Prevent accidental view changes while zooming** on, scroll twice in the same direction within 0.35 seconds. A normal zoom step counts as the first scroll. On a gamepad, keep zooming in the same direction for 0.3 seconds after reaching the limit. The perspective button still works immediately.

- 同时开启「混合视角模式」和越肩视角后，可独立开启「连续拉近时停在越肩」。连续拉近会停在越肩最近处。要进入第一人称，请暂停滚动超过 0.35 秒再拉近。手柄请先让摇杆回中或松开缩放键，再重新拉近。若已开启防误触，仍需满足上面的条件。<br>
  With hybrid and shoulder views enabled, turn on **Stop at shoulder view when zooming in** to pause at the closest shoulder distance. To enter first person, pause scrolling for more than 0.35 seconds, then zoom in again. On a gamepad, center the stick or release the zoom button before zooming in again. The zoom guard still applies if enabled.

- 「切换视角时显示提示」可独立开启。每次切换后，屏幕上方会短暂显示当前视角。此设置适用于所有预设。<br>
  Enable **Show view changes** independently to briefly display the new view at the top of the screen after each switch. This setting applies across all presets.

## 沉浸式镜头 / Immersive Camera

- 输入 `/pov`，在主导航打开「沉浸式镜头」（窄窗显示「沉浸」）。普通第三人称和步行越肩可分别开启，默认都关闭。用 `/pov immersive on` 同时开启两项，用 `/pov immersive off` 同时关闭。<br>
  Open `/pov` and select **Immersive Camera** in the main navigation (**Immersive** in narrow windows). Enable standard third person and on-foot shoulder view independently. Both are off by default. Use `/pov immersive on` or `/pov immersive off` to change both at once.

- 走路或跑步时，镜头随角色的实际步伐起伏，停步后逐渐平稳。轻微的俯仰和侧倾只作用于画面，不会改变角色的移动方向或视场角。骑乘时暂停。<br>
  The camera rises and falls with your character’s stride and settles when you stop. Gentle pitch and roll affect only the rendered view, leaving your heading and field of view unchanged. The effect pauses while mounted.

- 「轻柔」「自然」「强烈」三档各自记住两种视角的强度。「主动转镜时减弱」和「战斗时减弱」可分别开关。如果只想保留脚步、跳跃和落地等反馈，关闭「叠加技能镜头反馈」即可一并关闭普攻和 PvE 技能的镜头反馈。<br>
  **Gentle**, **Natural** and **Strong** each remember separate strengths for the two views. You can reduce motion while turning the camera, in combat, or both. Turn off **Layer skill camera feedback** to keep footsteps, jumps and landings while disabling motion from both auto-attacks and PvE skills.

- 已启用「第三人称也启用视点绑定」时，普通第三人称优先使用原有绑定。关闭该绑定即可体验沉浸式镜头。<br>
  If you use the legacy third-person viewpoint binding, it takes priority in standard third person. Disable that binding to try Immersive Camera.

## 镜头工作台 / Camera studio

1. 输入 /pov，在顶部选择第一人称、第三人称、步行越肩或骑乘越肩。找不到某项时，点放大镜或在设置窗口内按 Ctrl+K，试搜「坐骑太大」或「战斗拉近」。<br>
   Open /pov and choose First person, Third person, On-foot camera or Mounted camera. To find a setting, click the magnifier or press Ctrl+K in the window. Choose the Large mounts or Combat zoom shortcut.

2. 在「步行越肩」或「骑乘越肩」的「构图」页，切到「外部视角」。直接拖相机调肩位和高度，或点相机显示三轴，拖 Z 轴调距离。右上角小窗同步显示取景。拖空白处旋转，双击复位。切回「镜头视角」可拖十字微调构图。<br>
   Under either shoulder camera, open Framing → External view. Drag the camera to adjust side and height. Click it to reveal the axes and drag Z to change distance. The inset shows the shot as you edit. Drag empty space to orbit or double-click to reset. In Camera view, drag the crosshair to fine-tune framing.

3. 预览以当前设置模拟 12 秒的示例动作。运动页会加速、转弯再停下，飞行页会升降，滑翔页在第 1 至 6 秒模拟滑翔。拖时间轴暂停，点「对比调整前」查看进入该分组时的效果。对比不会撤销修改。<br>
   The preview runs a 12-second example using your settings. Motion accelerates, turns and stops. Flight climbs and descends. Glide simulates gliding from 1 to 6 seconds. Drag the timeline to pause. Select Before to compare with the settings you had when you opened the section. Your edits stay in place.

4. 第三人称和越肩预览会在可用时读取游戏镜头参数，否则使用示例值。第一人称从侧面展示眼位和可见范围。模型和路线均为示例，实际遮挡、装备和碰撞请在游戏里确认。<br>
   Third-person and shoulder previews use game camera measurements when available and sample values otherwise. The first-person diagram shows eye position and field of view from the side. Models and paths are illustrative. Check gear, obstructions and camera collision in game.

5. 点滑条旁的星标，再打开「实景调节 → 常用」，就能边看游戏画面边细调。点「返回工作台」返回工作台。窗口较窄时，用预览按钮在参数与画面之间切换。<br>
   Star a slider, then open Live tuning → Favorites to adjust it while watching the game. Use Back to studio to return to the studio. In narrow windows, the preview button switches between controls and preview.

## 功能 / Features

- **第一人称**　低头可看到身体、衣服和坐骑。新配置默认隐藏自己的头部并保留完整头影。镜头靠近时隐藏头部，离开后恢复。<br>
  **First person**　Look down to see your body, outfit and mount. New configurations hide your head as the camera approaches, retain its shadow and restore the head as the camera moves away.

- **操作与探头**　可分别设置左右、抬头和低头限位，抬头上限为 90°。接近边界时可柔和减速。到达限位后继续拖动可前伸或侧伸，距离、灵敏度与额外转角可调。停手保持，反向拖动收回。<br>
  **Controls & lean**　Set separate yaw, upward and downward limits, with up to 90° of upward travel and optional soft braking. Keep dragging at a limit to lean forward or sideways. Adjust distance, sensitivity and extra rotation. Stop to hold the lean or reverse to retract.

- **鼠标直控**　在「第一人称 → 操作与探头 → 鼠标直控」开启直控。默认可选择按住快捷键或按一下来呼出鼠标。关闭「进入第一人称时默认直控」后，每次进入时指针都可自由移动，按原快捷键切换直控。<br>
  **Direct mouse look**　Enable First person → Controls & lean → Direct mouse look. By default, choose whether to hold or tap the hotkey to release the cursor. Turn off Start with mouse look on to enter first person with a free cursor every time. Press the same hotkey to toggle mouse look.

- **鼠标与手柄**　直控时按住左键可自由观察。右键、右摇杆和鼠标直控转镜头时保留坐下、躺下等固定姿势。移动键和左摇杆仍可起身。<br>
  **Mouse and gamepad**　With mouse look active, hold the left button to look around. Right-drag, right-stick look and direct mouse look preserve sitting and dozing. Movement keys and the left stick still end the pose.

- **视点与跟随**　在「第一人称 → 视点 → 画面」设置加速时最多 30° 的额外视场角，随速行、慢跑增益、疾跑或快速骑乘的实际速度变化。在「跟随」中分别调整左右、上下和侧倾的关联度与平滑。<br>
  **Viewpoint and follow**　Under First person → Viewpoint → View, add up to 30° of field of view during Peloton, Jog, Sprint or fast mounted travel. The increase scales with speed. Under Follow, adjust yaw, pitch and roll weights and smoothing independently.

- **第三人称**　在「第三人称」页开启「第三人称电影镜头」。镜头向转弯方向轻移，直行或停步后回中。默认关闭，横移幅度默认 5%，回中时间默认 0.70 秒。拉远镜头后，横移和沉浸式镜头的位移、俯仰与侧倾都会减弱。6 米内强度不变，11 米时保留约 50%，20 米时保留约 11%。越肩视角不受影响。<br>
  **Third person**　Enable Cinematic third person on the Third person tab to pan into turns and recenter when you straighten out or stop. It starts off, with a default shift of 5% of screen width and a return time of 0.70 seconds. As you zoom out, cinematic panning and Immersive Camera movement, pitch and roll ease off. Both effects keep their full strength up to 6 m, then taper to about 50% at 11 m and 11% at 20 m. Shoulder view is unchanged.

- **视角切换**　在「通用 → 视角切换」开启「将越肩视角加入视角切换循环（启用越肩视角）」，即可用游戏原有切换键在三种视角间循环。从第一人称按一次回到第三人称，再按一次进入越肩。此开关与上坐骑自动切换相互独立。三种视角共用切换时长，默认 1.20 秒。进入第一人称时绕到脸前，退出时先抬过头顶再后移。<br>
  **Perspective switching**　Under General → Perspective switching, turn on **Add shoulder view to the cycle (enable shoulder view)**. From first person, press the perspective key once for third person and again for shoulder view. Automatic switching on mount works independently. All three transitions share one duration, initially 1.20 seconds. The camera approaches from in front of the face and exits over the head.

- **移动时切换**　在「通用 → 视角切换」可开启「移动时自动切换到越肩」。从第三人称起步会切入越肩，停稳后返回。手动选择的越肩会保留，第一人称不受影响。「战斗时不生效」默认开启，进战会恢复自动切换前的第三人称距离。<br>
  **Movement switching**　Under General → Perspective switching, enable Switch to shoulder view while moving. Start moving in third person to enter shoulder view and stop to return. Manual shoulder view and first person are unaffected. Pause in combat is on by default and restores the previous third-person distance when combat starts.

- **上坐骑时切换**　在「通用 → 视角切换」开启「上坐骑时自动切换到越肩」，从第一或第三人称上坐骑都会切入越肩。勾选「仅从第三人称自动切换」可保留第一人称。骑乘规则优先于移动规则，下坐骑时恢复原视角，手动切换过则保留手动选择。<br>
  **Mount switching**　Under General → Perspective switching, enable Switch to shoulder view on mount to switch from first or third person. Select Switch only from third person to keep first person when mounting. This rule takes priority over movement switching. Dismounting restores the previous view unless you switched manually.

- **上坐骑时的距离**　在「上坐骑时自动切换到越肩」下开启「继承第三人称距离」。从第三人称自动切入骑乘越肩时，沿用上坐骑前的距离，受滚轮范围限制。继承期间滚轮调整不会覆盖坐骑设置。修改基础距离或切换编辑对象即可结束继承。<br>
  **Mounting distance**　Under Switch to shoulder view on mount, enable Inherit third-person distance to keep your zoom within the wheel limits when mounting automatically switches you from third person. Scrolling then leaves the saved mount settings intact. Edit the base distance or switch profiles to stop inheriting.

- **下坐骑时的距离**　同一位置可单独开启「第三人称继承骑乘越肩距离」，默认关闭。从第三人称自动切入骑乘越肩后，若用滚轮调整过距离，下坐骑时会沿用滚轮选定的基础距离。速度、飞行和碰撞造成的临时变化不计入。手动切换视角会取消继承。<br>
  **Dismount distance**　Keep shoulder distance on dismount is a separate option under the same switch, off by default. If you entered shoulder view automatically from third person and adjusted zoom with the wheel, dismounting carries that base distance back to third person. Speed, flight and collision adjustments are excluded. Switching views manually cancels the transfer.

- **越肩运动**　步行和骑乘分别记住滚轮距离、缩放范围和跟随滞后。两者都能随速度拉远镜头，拉远与收回时长可分别调整。骑乘还可调停步回正和转弯惯性。<br>
  **Shoulder movement**　On-foot and mounted cameras remember separate zoom distances, wheel limits and tracking lag. Both can pull back with speed, with independent pullback and return times. Mounts also support stop recovery and turn inertia.

- **战斗与自由观察**　「步行越肩 → 战斗」可叠加肩位、高度和距离，分别设置进战和脱战过渡。两种越肩视角都可按住左键自由观察，默认松开后回正。<br>
  **Combat and free look**　On-foot camera → Combat adds side, height and distance offsets with separate entry and exit times. In either shoulder view, hold the left mouse button to look around. The camera recenters on release by default.

- **骑乘稳定**　在「骑乘越肩 → 运动 → 跟随与回正」分别调高「骑乘垂直稳定」和「骑乘左右稳定」，可减弱骑手上下颠簸和左右摇摆带来的镜头晃动。两项均可调 0%–100%，默认 0%（关闭）。只想调整一只坐骑时，先在顶栏选择「本坐骑」。<br>
  **Mounted stabilization**　Under **Mounted camera → Motion → Tracking & recovery**, adjust **Mounted vertical stabilization** for rider bounce and **Mounted lateral stabilization** for side-to-side sway. Both range from 0% to 100% and default to 0% (off). Select **This mount** in the top bar first to adjust just one mount.

- **骑乘自由观察**　在「骑乘越肩 → 运动 → 自由观察」关闭「左键观察后自动回正」，松开左键后保留观察角度，角色继续沿原方向移动。按住右键可重新转向。此项对所有坐骑生效。<br>
  **Mounted free look**　Under Mounted camera → Motion → Free look, turn off Recenter after left drag to keep the camera where you left it while continuing in your original direction. Hold the right button to steer again. This applies to all mounts.

- **坐骑设置**　骑乘时在「骑乘越肩」顶栏选择「本坐骑」或「共用」，决定构图、运动、飞行和滚轮距离保存到哪里。在「共用」下编辑会保留专属设置。骑着同一只坐骑切换地图后仍编辑「共用」，换乘或下坐骑后退出。要移除当前坐骑的专属设置，点「删除专属」并确认。<br>
  **Mount profiles**　While riding, choose This mount or Shared at the top of Mounted camera to set where framing, motion, flight and wheel zoom edits are saved. Shared editing preserves custom profiles. It stays active across area changes on the same mount and ends when you change mounts or dismount. To remove the current mount’s profile, select Delete custom and confirm.

- **大型坐骑**　骑乘肩位左右各可调 6 米，高度可向下 4 米或向上 6 米，基础距离范围为 0.25–20 米。直接调 Z 可扩展滚轮范围。游戏距离上限和墙面碰撞仍会限制实际距离。<br>
  **Large mounts**　Move up to 6 m left or right, 4 m down or 6 m up. Mounted base distance ranges from 0.25 to 20 m. Editing Z can extend wheel limits. Game zoom limits and wall collisions still apply.

- **飞行电影镜头**　在「骑乘越肩 → 飞行 → 电影镜头」开启后，镜头会提前看向弯道，俯冲时留出下方视野。在「镜头视角」拖金线调平飞位置、拖蓝框手柄调留白。准星短线随坐骑侧倾，可选始终显示、仅移动时显示或关闭。<br>
  **Cinematic flight**　Enable Mounted camera → Flight → Cinematic to look into turns and leave room below during dives. In Camera view, drag the gold line to place the rider in level flight and the blue handles to adjust lead room. The reticle banks with your mount and can show always, only while moving or never.

- **晃动与侧倾**　可调飞行晃动、转弯侧倾和天气晃动。强风、暴雨和暴雪带来的阵风晃动在平飞时最明显。<br>
  **Sway & bank**　Adjust flight sway, banking and weather response. Gusts in gales, heavy rain and blizzards are easiest to see in level flight.

- **滑翔效果**　在「骑乘越肩 → 飞行 → 滑翔效果」分别调整边缘径向模糊和微震。两项默认均为 35%，随速度增强，设为 0% 可单独关闭。拖影会随飞行方向变化，可能影响画面边缘的游戏界面。若帧率下降，可调低模糊强度。另可开启滑翔广角，增加 0–60° 视场角，分别设置进出延迟和过渡时间。<br>
  **Glide**　Under Mounted camera → Flight → Glide, adjust radial edge blur and vibration independently. Both scale with speed and default to 35%. Set either to 0% to disable it. Blur follows your flight path and may soften the HUD at screen edges. Lower the blur strength if your frame rate drops. Optional glide FOV adds up to 60° with separate entry and exit delays and transition times.

- **预设**　点击顶栏书签图标管理预设，支持导入 JSON、导出单套或全部。预设包含视点校准、第一人称、第三人称、步行越肩和骑乘共用设置。切换或导入预设会保留坐骑专属设置。<br>
  **Presets**　Use the bookmark in the top bar to manage presets. Import JSON or export one preset or all of them. Presets include calibration, first-person and third-person options, on-foot and shared mounted settings. Switching or importing presets preserves individual mount profiles.

- **集体动作**　在「通用 → 高级」开启集体动作视点绑定。选中自己时视点跟随拍照角色的头部，选中其他角色时使用游戏镜头。默认关闭，随预设保存。<br>
  **GPose**　In General → Advanced, enable Bind camera position in GPose. Select yourself to follow your posed character’s head or another character to use the game camera. This option starts off and is saved with presets.

- **界面语言**　新配置默认中英对照。标签随 Dalamud 的界面语言显示，悬停可查看双语说明。可在「通用 → 界面」切换语言。<br>
  **Language**　New configurations use bilingual mode. Labels follow the Dalamud UI language, and hovering reveals bilingual help. Change the language under General → Interface.

### 身体姿态视角 / Body-relative view

在「第一人称 → 跟随 → 身体姿态」可开启「视角与限位跟随身体姿态」，默认关闭。弯腰 90° 时平视方向朝地面，抬头 90° 可看到前方。移动时减弱持续前倾的影响，停稳后恢复完整跟随。<br>
Enable Body-relative view and look limits under First person → Follow → Body-relative view. It starts off. With a 90° bow, looking straight ahead points at the ground. Looking up 90° reaches the horizon. Movement reduces the effect of sustained forward lean. Full tracking returns when you stop.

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

`/pov` 打开设置。`/pov toggle` 切换插件启用状态。<br>
`/pov` opens settings. `/pov toggle` enables or disables the plugin.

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

感谢 @sloyth 在 [PR #2](https://github.com/pascalial98-hue/POVPlus/pull/2) 中贡献沉浸式镜头的初版实现与测试。POV+ 在此基础上增强了步态位移，加入画面俯仰和侧倾，并调整了设置入口、普攻反馈和旧预设兼容性。<br>
Thanks to @sloyth for the original Immersive Camera implementation and tests in [PR #2](https://github.com/pascalial98-hue/POVPlus/pull/2). POV+ built on that work with more pronounced camera bob, visual pitch and roll, a dedicated settings page, and updates to auto-attack feedback and older preset handling.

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
