# Changelog / 更新记录

## 2.1.6.0 — 2027-01-02

- 在「骑乘越肩 → 运动 → 跟随与回正」新增「骑乘垂直稳定」和「骑乘左右稳定」，分别减弱骑手起伏和左右摇摆造成的镜头晃动。两项默认均为 0%（关闭），可按坐骑分别保存。<br>
  Under **Mounted camera → Motion → Tracking & recovery**, use **Mounted vertical stabilization** to reduce rider bounce and **Mounted lateral stabilization** to reduce sway. Both default to 0% (off) and can be saved per mount.

- 混合视角模式下，用滚轮或手柄缩放切换视角时不再播放提示音。越肩与普通第三人称之间会平滑调整构图，过渡中可继续缩放、转动镜头或反向滚动。<br>
  Switching views by wheel or gamepad zoom is now silent in **Hybrid view mode**. Framing blends smoothly between shoulder and standard third-person views while you keep zooming, turn the camera or reverse direction.

- 在「通用 → 视角切换」同时开启混合视角模式和越肩视角后，可开启「连续拉近时停在越肩」（默认关闭）。到达越肩最近处后，暂停滚动超过 0.35 秒再拉近即可进入第一人称。使用手柄时，先让摇杆回中或松开缩放键再拉近。已开启的防误触仍然生效。<br>
  Under **General → Perspective switching**, enable hybrid and shoulder views to use **Stop at shoulder view when zooming in** (off by default). At the closest shoulder distance, pause scrolling for more than 0.35 seconds before zooming in again to enter first person. On a gamepad, center the stick or release the zoom button first. The zoom guard still applies if enabled.

- 鼠标悬停在设置开关上时，整行高亮，便于看清开关对应的选项。<br>
  Hovering over a toggle highlights the full row so you can match it to its label.

## 2.1.5.0 — 2027-01-02

输入 `/pov`，打开「通用 → 视角切换」。以下三项默认关闭。<br>
Open `/pov` and go to **General → Perspective switching**. All three options are off by default.

- 开启「混合视角模式」，用鼠标滚轮或手柄缩放即可在第一人称和第三人称之间切换。再开启「将越肩视角加入视角切换循环（启用越肩视角）」，从第一人称拉远会先进入越肩，超过越肩最远距离后切到第三人称。拉近时顺序相反。<br>
  Turn on **Hybrid view mode** to zoom between first and third person with the mouse wheel or gamepad. With **Add shoulder view to the cycle (enable shoulder view)** also on, zooming out from first person takes you into shoulder view, then into third person past the far shoulder limit. Zoom in to reverse the order.

- 开启「缩放切换防误触」后，滚轮需在 0.35 秒内同向滚动两次，正常缩放也算第一次。手柄需在到达边界后继续同向缩放 0.3 秒。手动按视角切换键仍会立即切换。<br>
  With **Prevent accidental view changes while zooming** on, scroll twice in the same direction within 0.35 seconds. A normal zoom step counts as the first scroll. On a gamepad, keep zooming in the same direction for 0.3 seconds after reaching the limit. The perspective button still works immediately.

- 「切换视角时显示提示」可独立开启。每次切换后，屏幕上方会短暂显示当前视角。此设置适用于所有预设。<br>
  Enable **Show view changes** independently to briefly display the new view at the top of the screen after each switch. This setting applies across all presets.

## 2.1.4.0 — 2027-01-02

- 滑翔转弯、爬升或俯冲时，画面边缘的拖影会跟随实际飞行方向。模糊范围更广，高强度下拖影更长，画面中央保持清晰。<br>
  As you turn, climb or dive during a glide, streaks at the edges follow your flight path. Blur covers a wider area and produces longer streaks at high settings while the center stays clear.

- 更新会保留共用和各坐骑的强度设置。高强度可能增加显卡负担。如果效果太强或帧率下降，在「骑乘越肩 → 飞行 → 滑翔效果 → 边缘径向模糊」调低强度，设为 0% 即可关闭。<br>
  The update keeps your shared and per-mount settings. High blur settings can increase GPU load. If the effect feels too strong or your frame rate drops, lower **Mounted camera → Flight → Glide → Radial edge blur** or set it to 0% to turn it off.

## 2.1.3.0 — 2027-01-02

- 在「通用 → 视角切换 → 上坐骑时自动切换到越肩」下新增「第三人称继承骑乘越肩距离」，默认关闭。开启后，从第三人称自动切入越肩并用滚轮调过距离，下坐骑就会沿用这个距离。没动过滚轮时仍恢复上坐骑前的距离。<br>
  Under **General → Perspective switching → Switch to shoulder view on mount**, enable **Keep shoulder distance on dismount** (off by default). If you entered shoulder view automatically from third person, scrolling while mounted now sets your distance on dismount. Without a wheel adjustment, your original distance is restored.

- 两个方向的距离继承可分别开启。速度、飞行和碰撞造成的临时变化不会带回第三人称。骑乘中手动切换视角仍会取消自动返回。<br>
  You can enable each direction independently. Temporary changes from speed, flight and collisions stay out of the return distance. Switching views manually during a ride still cancels the automatic return.

- 修复出副本回到原地图时，角色已恢复骑乘却没有重新进入自动越肩的问题。切图时短暂识别不到同一只坐骑，也会保留「共用」编辑选择。<br>
  Fixed automatic shoulder view when the game has already remounted you on returning to the original area after a duty. A brief loss of mount identification while loading no longer drops **Shared** editing on the same mount.

- 设置窗口顶栏会显示游戏中实际生效的视角。退出第一人称会先回到第三人称。开启「将越肩视角加入视角切换循环」后，再按一次切换键即可进入越肩。<br>
  The settings header now shows the active in-game view. Leaving first person takes you to third person. With **Include shoulder view in the perspective cycle** enabled, press the perspective key once more to enter shoulder view.

感谢 Silly-Moogle 在 [Issue #3](https://github.com/pascalial98-hue/POVPlus/issues/3) 补充了复现步骤和双向距离继承的建议。<br>
Thanks to Silly-Moogle for the reproduction steps and the suggestion to carry zoom in both directions in [Issue #3](https://github.com/pascalial98-hue/POVPlus/issues/3).

## 2.1.2.0 — 2027-01-01

- 普通第三人称下，镜头拉得越远，转弯时电影镜头的横移幅度就越小。沉浸式镜头的起伏、俯仰、侧倾和动作反馈也会同步减弱。<br>
  In standard third person, the camera pans less into turns as you zoom out. Immersive Camera also reduces bob, pitch, roll and motion from actions.

- 6 米内保留原有强度，11 米时约为原来的 50%，20 米时约为 11%。拉近镜头就会平滑恢复，无需调整设置或预设。第一人称和越肩视角保持原样。<br>
  Motion stays unchanged within 6 m, then tapers to about 50% of its previous strength at 11 m and 11% at 20 m. Zoom back in to restore it smoothly. No settings or preset changes are needed. First-person and shoulder views are unchanged.

## 2.1.1.0 — 2027-01-01

本次更新加入五项可选操作，保留原有默认行为。<br>
This update adds five options. Your existing controls stay the same by default.

- 在「第一人称 → 操作与探头 → 鼠标直控」关闭「进入第一人称时默认直控」，每次切入第一人称都会保留鼠标指针。按原快捷键即可开关直控。<br>
  In **First person → Controls & lean → Direct mouse look**, turn off **Start with mouse look on** to start each session with the cursor free. Press your existing hotkey to toggle mouse look.

- 骑乘时可在「骑乘越肩」顶栏选择「本坐骑」或「共用」。切到「共用」可边骑边调共用设置，原来的坐骑专属设置会保留。<br>
  While riding, choose **This mount** or **Shared** at the top of **Mounted camera**. You can edit shared settings without losing the current mount’s custom profile.

- 在「通用 → 视角切换 → 上坐骑时自动切换到越肩」开启「仅从第三人称自动切换」，从第一人称上坐骑时就会保留第一人称。<br>
  Under **General → Perspective switching → Switch to shoulder view on mount**, enable **Switch only from third person** to stay in first person when mounting.

- 同处可单独开启「继承第三人称距离」。从第三人称自动切入骑乘越肩时，镜头会沿用原距离，并限制在滚轮范围内。继承期间的滚轮调整只对本次骑乘生效。<br>
  **Inherit third-person distance** keeps your previous distance within the wheel limits when mounting switches you from third person to shoulder view. While inheritance is active, wheel changes last only for that ride.

- 在「骑乘越肩 → 运动 → 自由观察」关闭「左键观察后自动回正」，松开左键后镜头会停在当前角度。持续移动时保持原来的行进方向，右键可重新控制方向。<br>
  In **Mounted camera → Motion → Free look**, turn off **Recenter after left drag** to keep the viewing angle when you release the left button. Your current movement continues in the original direction. Right-drag to steer again.

感谢 Silly-Moogle 在 [Issue #3](https://github.com/pascalial98-hue/POVPlus/issues/3) 提出的建议。<br>
Thanks to Silly-Moogle for these suggestions in [Issue #3](https://github.com/pascalial98-hue/POVPlus/issues/3).

## 2.1.0.0 — 2027-01-01

- 输入 `/pov`，在主导航打开「沉浸式镜头」（窄窗显示「沉浸」）。普通第三人称和步行越肩可分别开启，默认都关闭。用 `/pov immersive on` 同时开启两项，用 `/pov immersive off` 同时关闭。<br>
  Open `/pov` and select **Immersive Camera** in the main navigation (**Immersive** in narrow windows). Enable standard third person and on-foot shoulder view independently. Both are off by default. Use `/pov immersive on` or `/pov immersive off` to change both at once.

- 走路或跑步时，镜头随角色的实际步伐起伏，停步后逐渐平稳。轻微的俯仰和侧倾只作用于画面，不会改变角色的移动方向或视场角。骑乘时暂停。<br>
  The camera rises and falls with your character’s stride and settles when you stop. Gentle pitch and roll affect only the rendered view, leaving your heading and field of view unchanged. The effect pauses while mounted.

- 「轻柔」「自然」「强烈」三档各自记住两种视角的强度。「主动转镜时减弱」和「战斗时减弱」可分别开关。如果只想保留脚步、跳跃和落地等反馈，关闭「叠加技能镜头反馈」即可一并关闭普攻和 PvE 技能的镜头反馈。<br>
  **Gentle**, **Natural** and **Strong** each remember separate strengths for the two views. You can reduce motion while turning the camera, in combat, or both. Turn off **Layer skill camera feedback** to keep footsteps, jumps and landings while disabling motion from both auto-attacks and PvE skills.

- 旧预设缺少新增选项时，插件会按默认值比对，避免刚应用就显示「已修改」。<br>
  Older presets now use defaults for missing options when compared with your settings, so applying one no longer triggers a false **Modified** badge.

感谢 @sloyth 在 [PR #2](https://github.com/pascalial98-hue/POVPlus/pull/2) 中贡献沉浸式镜头的初版实现与测试。POV+ 在此基础上增强了步态位移，加入画面俯仰和侧倾，并调整了设置入口、普攻反馈和旧预设兼容性。<br>
Thanks to @sloyth for the original Immersive Camera implementation and tests in [PR #2](https://github.com/pascalial98-hue/POVPlus/pull/2). POV+ built on that work with more pronounced camera bob, visual pitch and roll, a dedicated settings page, and updates to auto-attack feedback and older preset handling.

## 2.0.0.0 — 2026-12-26

- 打开 `/pov`，在「步行越肩」或「骑乘越肩」中选择「构图 → 外部视角」。直接拖动相机调整肩位和高度，点选相机后可沿 X、Y、Z 轴单独调整。右上角小窗同步显示取景，松手时保存。<br>
  Open `/pov` and choose **Framing → External view** under On-foot camera or Mounted camera. Drag the camera to set side and height, or click it to reveal the X, Y and Z handles. The inset updates while you drag. Release to save.

- 「镜头视角」与「外部视角」共用三维场景和镜头参数。可以暂停、拖动时间轴，或对比进入分组时的设置。预览尽量读取游戏镜头的视场角、画幅和俯仰角。纸飞机、人物与路线用于演示，实际坐骑大小和场景碰撞请在游戏中确认。<br>
  **Camera view** and **External view** share the same 3D scene and camera settings. Pause, scrub or compare with the settings you had when you opened the section. The preview uses the game's field of view, aspect ratio and pitch when available. The models and route are illustrative. Check mount size and terrain clearance in game.

- 在设置窗口按 `Ctrl+K` 搜索选项。点击滑条旁的星标，在「实景调节 → 常用」里边看游戏画面边调参数。已有镜头预设和坐骑配置继续可用。<br>
  Press `Ctrl+K` in settings to find an option. Star sliders and open **Live tuning → Favorites** to adjust them while watching the game. Existing presets and mount profiles carry over.

## 1.8.9.5 — 2026-12-26

- 骑乘越肩新增「滑翔速度感」。滑翔加速时，画面边缘出现径向模糊，镜头轻微上下震动。滑翔结束后两项效果逐渐淡出，飞行方向不受影响。<br>
  **Glide speed effects** add radial edge blur and subtle, mostly vertical vibration as you pick up speed. Both fade out when the glide ends and leave steering unchanged.

- 在 `/pov` → 骑乘越肩 → 飞行中分别调整两项强度，默认均为 35%，设为 0% 可单独关闭。设置按坐骑保存，无需开启飞行电影镜头或滑翔广角。<br>
  Adjust each effect under `/pov` → Mounted camera → Flight. Both default to 35%. Set either to 0% to turn it off. Settings are saved per mount and work independently of Cinematic flight and glide FOV.

- 径向模糊会保留画面中央的清晰度，屏幕边缘的游戏界面可能略显模糊。低帧率下会自动减弱微震。<br>
  Radial blur keeps the center clear but may soften the game HUD near the edges. Vibration automatically eases off at low frame rates.

## 1.8.9.4 — 2026-12-23

- 骑乘越肩会自动识别坐骑。骑乘时调整构图、运动、飞行或滚轮距离，就会为这只坐骑单独保存整套设置。换回小坐骑时，镜头也会回到它自己的位置。<br>
  POV+ now recognizes each mount. Change framing, motion, flight or wheel zoom while riding to save the full setup for that mount. Switch back to a smaller mount and its camera position returns automatically.

- 骑乘构图的肩位可向左右各移 6 米，高度可向下调 4 米或向上调 6 米，基础距离可调 0.25–20 米。直接调整 Z 可扩展滚轮范围。步行越肩的范围保持不变。<br>
  Move the mounted camera up to 6 m left or right, 4 m down or 6 m up. Base distance now ranges from 0.25 to 20 m. Editing Z directly can extend the wheel range. On-foot limits stay the same.

- 未单独调整的坐骑沿用原有共用设置。下坐骑后可编辑共用设置。骑乘时在 `/pov` → 骑乘越肩选择「恢复共用」并确认，即可删除当前坐骑的专属设置。普通预设只包含骑乘共用设置。<br>
  Mounts you haven’t customized use your existing shared settings. Dismount to edit them. To remove one mount’s profile, ride it and choose **Use shared** under `/pov` → Mounted camera, then confirm. Camera presets include only the shared mount settings.

## 1.8.9.3 — 2026-12-20

- 骑乘越肩的「飞行电影镜头」在转弯、爬升和俯冲时会提前减速，减少接近留白边界时的急停和回弹。<br>
  In **Cinematic flight**, the camera eases into turns, climbs and dives as the rider approaches the edge of the frame. This reduces abrupt stops and bounce.

- 滑翔冲刺时，镜头会根据当前视场角和距离调整整段移动幅度，减轻甩到边缘后短暂停住、反向转弯时跟不上操作的问题。<br>
  During a fast glide, the camera now accounts for your field of view and zoom throughout the turn. This helps it move off the edge sooner when you steer back.

- 缓动自动生效，沿用现有留白、滑翔视场角和过渡时间设置。<br>
  The new easing works automatically with your existing framing, glide FOV and transition settings.

## 1.8.9.2 — 2026-12-20

- 在 `/pov` → 通用 → 视角切换 →「移动时自动切换到越肩」下新增「战斗时不生效」，默认开启。战斗中走位时，镜头会保持你选定的第三人称距离。<br>
  **Pause in combat** is on by default under `/pov` → General → Perspective switching → **Switch to shoulder view while moving**. Moving in combat no longer switches you out of your chosen third-person distance.

- 如果进战前因移动自动切入越肩，进战时镜头会平滑回到原来的第三人称距离。手动选择的越肩会保留。脱战后恢复自动切换。<br>
  If movement put you in shoulder view, entering combat eases the camera back to your previous third-person distance. Shoulder view stays active if you selected it manually. Automatic switching resumes after combat.

- 新选项随镜头预设保存。想在战斗中继续自动切换时，关闭「战斗时不生效」即可。<br>
  Camera presets save this option. Turn off **Pause in combat** to keep switching automatically during combat.

## 1.8.9.1 — 2026-12-19

- 改善「第三人称电影镜头」在连续点按 WASD 时的稳定性。快速换向或松开侧移键时，镜头不再把每次方向变化都当作急转弯。<br>
  **Cinematic third person** now filters brief changes of direction, reducing camera sway when you tap WASD or release a strafe key.

- 持续按住 A 或 D 侧移时，镜头横移幅度降低 80%。随角色转动视角跑弯时，仍可达到设定的横移幅度。原有预设和回中时间保持不变。<br>
  Holding A or D now shifts the camera 80% less. Turning the camera with your character through a bend still allows the full configured shift. Your presets and recenter time stay the same.

## 1.8.9.0 — 2026-12-19

- 在 `/pov` → 通用 中新增「第三人称电影镜头」，默认关闭。移动中转弯时，镜头轻轻向弯道内侧平移，让你看清前方的路。直行或停步后，镜头平滑回中。<br>
  Enable **Cinematic third person** under `/pov` → General. The camera pans gently into turns to show more of the road ahead, then eases back to center as you straighten out or stop. This option is off by default.

- 「横移幅度」默认设为画面宽度的 5%，「回中时间」默认 0.70 秒。悬停可查看动态演示，两项参数和开关都随镜头预设保存。<br>
  **Horizontal shift** defaults to 5% of the screen width and **Recenter time** to 0.70 seconds. Hover over a control for an animated preview. Camera presets save both values and the toggle.

- 仅在普通第三人称下生效，保留原有缩放和视场角。切入越肩、第一人称或集体动作（GPose）时暂停。<br>
  The effect keeps your existing zoom and field of view. It pauses in shoulder view, first person and GPose.

## 1.8.8.0 — 2026-12-19

- 在 `/pov` → 通用 → 视角切换 中新增「移动时自动切换到越肩」，默认关闭，随镜头预设保存。无需将越肩加入手动切换循环。<br>
  Enable **Switch to shoulder view while moving** under `/pov` → General → Perspective switching. This option is off by default, saves with camera presets and works even when shoulder view is outside the manual cycle.

- 从第三人称持续移动约 0.08 秒后自动切入越肩，停稳约 0.45 秒后回到第三人称。短暂停步或换方向时镜头保持稳定。自动切换沿用已有的过渡时间，不播放切换音效。<br>
  Start moving in third person for about 0.08 seconds to enter shoulder view. Stop for about 0.45 seconds to return. Brief pauses and turns keep the camera steady. Automatic switches use your transition duration and play no sound.

- 手动选择越肩后，停下仍保持越肩。移动中手动切回第三人称，下次起步才会再次自动切换。第一人称不受此功能影响。如果同时开启「上坐骑时自动切换到越肩」，骑乘期间优先使用坐骑设置。<br>
  Choose shoulder view manually and it stays on when you stop. Switch back to third person while moving and it stays there until you stop and start again. This feature leaves first person alone. **Switch to shoulder view on mount** takes priority while riding if both options are enabled.

## 1.8.7.1 — 2026-12-18

- 修复集体动作（GPose）中视点未跟随拍照角色的问题。选中自己时，镜头跟随拍照角色的头部。选中其他角色时，恢复游戏原生镜头。<br>
  Fixed camera binding in GPose. Select yourself to follow your posed character’s head. Select another character to return to the game camera.

- 在 `/pov` → 通用 → 高级 中开启「集体动作（GPose）中启用视点绑定」。更新会保留原有设置。如果加载旧预设后绑定关闭，请重新开启并保存该预设。<br>
  Enable **Bind camera position in GPose** under `/pov` → General → Advanced. The update preserves your settings. If an older preset turns binding off, enable it again and save the preset.

## 1.8.7.0 — 2026-12-12

- 在 `/pov` → 骑乘越肩 → 飞行 → 飞行电影镜头 中，飞行准星改为居中的白点和两条短线。短线随骑乘模型侧倾，原生飞行和使用 AeroFlight 时都能显示。<br>
  Under `/pov` → Mounted camera → Flight → Cinematic flight, the reticle now shows a fixed white dot and two short lines that tilt with your mount. It works with or without AeroFlight.

- 「飞行准星」默认始终显示，也可选「仅移动时显示」或「关闭」。仅移动时，爬升和下降也会显示准星，悬停后淡出。选项随预设保存。关闭准星不会关闭电影镜头或飞控引导线。<br>
  The flight reticle defaults to **Always visible**. Choose **Only while moving** to keep it visible during climbs and descents and fade it out when hovering. **Off** hides only the reticle. Camera presets save your choice.

- 修复开启电影镜头后飞行晃动不明显的问题。平飞时能感受到轻微的气流起伏，转弯时保留骑乘越肩的跟随滞后和惯性。晃动强度仍由「飞行晃动与侧倾」控制。<br>
  Fixed an issue that made flight sway hard to see in cinematic flight. You can feel gentle air movement during level flight, and turns retain your mounted camera's follow lag and inertia. Adjust the effect under flight sway and banking.

## 1.8.6.0 — 2026-12-12

- 在 `/pov` → 通用 → 视角切换 中新增「上坐骑时自动切换到越肩」，默认关闭。开启后，从第一人称或普通第三人称上坐骑会自动切到越肩，下坐骑时恢复原视角。<br>
  Enable **Switch to shoulder view on mount** under `/pov` → General → Perspective switching. This option is off by default. Mounting from first or third person switches to shoulder view, and dismounting restores your previous view.

- 骑乘中只要手动切过视角，下坐骑时就保留最后的选择。用滚轮调距离或按住左键自由观察，仍会在下坐骑时恢复原视角。<br>
  If you switch views manually during a ride, you keep your last choice when you dismount. Adjusting zoom or holding the left mouse button to look around still lets the camera return to your original view.

- 可以只在上坐骑时启用越肩，无需改动平时的视角切换循环。开关随镜头预设保存。<br>
  Keep your usual perspective cycle and use shoulder view only when mounted. Camera presets save this preference.

## 1.8.5.0 — 2026-12-12

- 新增「飞行电影镜头」，默认关闭。将越肩视角加入视角切换循环后，在 `/pov` → 骑乘越肩 → 飞行 中开启。飞行时准星固定在画面中央。<br>
  Cinematic flight is off by default. Add shoulder view to the camera cycle, then enable Cinematic flight under `/pov` → Mounted camera → Flight. The reticle stays centered while airborne.

- 镜头会提前看向弯道，出弯时带着惯性回正。爬升和俯冲时，人物的位置随飞行方向上下移动。直飞时过滤细微的方向变化，减少左右摆动。<br>
  The camera looks into turns and eases back as you straighten out. Climbing and diving shift the rider vertically. Small course corrections are filtered to reduce side-to-side motion in straight flight.

- 可调整平飞时的人物位置、水平和垂直留白、过渡时间、前瞻强度及机动时的额外拉远。这些设置随预设保存。自由观察时暂停换边，悬停后回到原肩位。<br>
  Presets save your level flight position, horizontal and vertical lead room, transition time, look-ahead strength and maneuver pullback. Free look pauses side changes. Hovering restores your usual shoulder position.

## 1.8.4.0 — 2026-12-07

- 设置页采用图标的深蓝、金色和青蓝配色。游戏窗口内可以透过毛玻璃看到场景；拖动标题栏时，侧栏、控件和点击区域同步移动。<br>
  The settings window uses the icon’s navy, gold and cyan palette. Frosted glass lets the game scene show through. Dragging the header now moves the sidebar, controls and click targets together.

- 在步行或骑乘越肩的「构图」页点选相机，即可拖动三轴调整肩位、高度和距离。滚轮范围在同一视图中可见。<br>
  Select the camera in either shoulder view’s Framing tab and drag its axes to adjust side, height and distance. The preview also shows the scroll-wheel zoom range.

- 悬停设置名称或问号可预览镜头效果。「身体姿态」并排演示原地弯腰与跑动前倾，金色箭头表示镜头朝向。可在「通用 → 界面」关闭动态演示。<br>
  Hover over supported settings or help icons to preview their effects. Body-relative view compares a standing bow with a running lean. The gold arrow shows where the camera points. Turn off animated previews under General → Interface.

- 首次引导和重新校准共用设置页内的正面、侧面图示和实时视点。每次可微调 0.001 m，保存后生效，取消或离开会放弃草稿。<br>
  First-use setup and recalibration share the same settings page, with front and side guides and a live viewpoint marker. Fine-tune in 0.001 m steps. Save to apply your offsets, or leave the page to discard them.

## 1.8.3.2 — 2026-12-05

- 修复从第一人称切回第三人称后，镜头仍受第一人称俯仰角度限制的问题。即使在探头时切换，也会恢复原来的上下转动范围。<br>
  Fixed an issue where the third-person camera kept the first-person pitch limits. Switching back now restores the original vertical range, even while leaning.

## 1.8.3.1 — 2026-12-05

- 修复第一人称下自己的坐骑靠近镜头时可能整只消失的问题。无需开启「保留近镜头的其他角色与物件」。<br>
  Fixed an issue where your mount could disappear when close to the first-person camera. This works with “Keep nearby characters and objects visible” turned off.

## 1.8.3 (1.8.3.0) — 2026-11-29

- 第三人称、越肩与第一人称共用切换时长，默认 1.20 秒。越肩进入第一人称时沿头侧绕到脸前，退出时先抬过头顶再后移。三段切换都缓起缓停，进入越肩时也会播放游戏原有的切换音效。<br>
  Third person, shoulder view and first person share a transition duration of 1.20 seconds by default. The camera approaches first person from in front of the face and rises over the head on the way out. Each move eases in and out, and entering shoulder view plays the native switch sound.

- 第一人称可设置 0–30° 的额外视场角。步行和普通跑步维持基础视野，速行、慢跑增益、冲刺及快速骑乘时随实际速度拉宽。<br>
  First person can add up to 30° of FOV. Walking and normal running use the base FOV. Peloton, Jog, Sprint and fast mounted travel widen it according to actual speed.

- 跟随身体姿态时，移动中的持续前倾更少把镜头拉向地面，仍保留转向、侧倾、头部跟随与步伐起伏。停下后恢复完整姿态跟随。<br>
  In body-relative view, sustained forward lean pulls the moving camera down less. Torso yaw, roll, head tracking and natural bob remain, with full posture tracking when stopped.

- 骑乘越肩新增可调的天气晃动。强风、暴雨和暴雪等天气会叠加阵风，平飞时最明显。<br>
  Mounted shoulder view adds adjustable weather sway. Gales, heavy rain and blizzards add gusts that are strongest in level flight.

## 1.82 (1.8.2.0) — 2026-11-25

- 步行和骑乘越肩均支持左键自由观察。松开左键后，镜头平滑回位，人物沿原方向继续移动。回位途中可按右键接管方向。<br>
  Hold the left mouse button to look around in either shoulder view. On release, the camera eases back while your character keeps moving in the original direction. Hold the right button to steer during the return.

- 速度拉远新增独立的拉远和收回过渡时间，步行和骑乘各自保存，也可随镜头预设导入导出。<br>
  Speed-based zoom now has independent pullback and return times for on-foot and mounted cameras. Both settings are saved in camera presets and included in JSON import and export.

- 越肩镜头会在落地或下坐骑后检测持续偏高的镜头，并平滑恢复高度。<br>
  The shoulder camera detects and gently corrects a height that stays too high after landing or dismounting.

## 1.81 (1.8.1.0) — 2026-11-22

- 在 /pov 的「预设」页保存、应用和管理多套镜头设置。支持把单套或全部预设导出为 JSON。导入后可从列表选择并应用，同名会自动加编号。<br>
  Use the Presets page in /pov to save, apply and manage multiple camera setups. Export one preset or all of them to JSON. Imported presets are added to the list, with duplicate names numbered automatically.

- 骑乘越肩新增可选的滑翔广角，额外视场角可调 0–60°。进入和退出滑翔分别可设延迟和过渡时间。过渡设为 0 时沿用游戏自带缓动。<br>
  Mounted shoulder view can widen the field of view by up to 60° when the mount glides. Glide entry and exit have separate delays and transition times. A transition of 0 uses the game’s camera easing.

- 修复第三人称近距离缩放会影响越肩视场角的问题。进入越肩时采用常规视场角，回到第三人称时恢复原有缩放。<br>
  Fixed shoulder view inheriting the optical zoom from close-range third person. Shoulder view uses the normal field of view and restores your optical zoom when you return to third person.

## 1.8.0.0 — 2026-11-22

- 步行越肩可单独设置战斗肩位、高度和距离，并分别调整进战、脱战的过渡时间。<br>
  On foot, set shoulder position, height and distance offsets for combat, with separate transition times for entering and leaving combat.

- 步行和骑乘可分别开启随速度拉远。常速移动时只稍微拉远，加速后变化更明显，停稳后回到滚轮选定的距离。<br>
  Enable speed-based zoom separately on foot and on mounts. The camera pulls back slightly at cruising speed and farther as you accelerate, then returns to your chosen zoom when you stop.

- 飞行坐骑可调镜头晃动强度和转弯侧倾角，悬停或落地后平滑回稳。<br>
  Adjust camera sway and turn banking on flying mounts. The camera settles smoothly when hovering or landing.

- 改善步行上下长台阶时的高度跟随，让角色在画面中保持同一高度。<br>
  Improved on-foot tracking on long staircases keeps the character at a more consistent height in the frame.

- 精简第一人称外观和特效设置的中英文名称，补充完整头影和近物件的适用条件。<br>
  Simplified the Chinese and English appearance and effect settings and clarified when full head shadows and nearby object visibility apply.

## 1.7.0.0 — 2026-11-22

- 在 /pov 的「通用」页开启越肩后，用游戏原有的视角切换键依次切换第三人称、越肩和第一人称。越肩默认关闭。<br>
  Enable shoulder view in the General page of /pov to cycle through third person, shoulder view and first person with the game's perspective toggle. Shoulder view is off by default.

- 步行和骑乘分别记住滚轮距离，可独立调整肩位和缩放范围。骑乘时还可调整跟随滞后、停步回正和转弯惯性。<br>
  On-foot and mounted views remember their own zoom distance and have separate framing and zoom limits. Mounts also have adjustable tracking lag, recovery when stopping, and cornering sway.

- 在越肩视角下切换场景后，会重新进入越肩。退出第一人称时，视场角上下限按当前生效值恢复，以便与其他相机设置共用。<br>
  Shoulder view resumes after changing areas. When leaving first person, the plugin restores the active field-of-view limits so it can coexist with other camera settings.

- 设置按通用、第一人称、越肩分组。窗口较窄时，通过顶部菜单切换页面。<br>
  Settings are grouped by general, first-person and shoulder controls. In narrower windows, use the menu at the top to switch pages.

## 1.6.1.4 — 2026-11-12

- 新增可独立开启的“视角与限位跟随身体姿态”，默认关闭。以躯干作为正视基准，弯腰 90° 时正视地面，抬头 90° 可看向前方；转头范围和探头方向随身体姿态变化。<br>
  Add an independent, default-off Body-relative view and look limits option. The torso defines the neutral view: a 90° bow looks at the ground, while looking up 90° reaches the horizon. Look limits and leaning directions follow body posture.

- **使用建议：此选项适合静止姿态观察，不适合移动时使用；即使有平滑处理，跑动时仍可能明显晃动。**<br>
  **Usage note: This option is intended for viewing stationary poses, not for use while moving. Running may still cause noticeable camera sway even with smoothing.**

- 抬头上限放宽到 90°，头颈跟随只叠加相对躯干的变化，避免重复计算弯腰；移动时加入旋转平滑，停下后逐渐恢复。鼠标转头及原有视点位置不经过这层平滑。<br>
  Raise the upward look limit to 90°. Head follow adds only motion relative to the torso to avoid counting bends twice. Smooth animation rotation while moving and restore the stationary response gradually after stopping; mouse input and viewpoint position bypass this smoothing.

- 已添加本分支仓库的用户直接在 Dalamud 安装器更新，无需更换库链接或重装；保留 `PovPlus` 内部标识、API 15 和现有配置。<br>
  Existing users of this fork can update directly in the Dalamud installer, without changing the repository URL or reinstalling. Keep the `PovPlus` identity, API 15 and saved settings.

- 本地测试版已获得游戏内确认；146,981 项离线断言、129 条英文翻译覆盖及发布编译通过。移动使用的限制如上，不代表已验证所有种族、动作模组或国际服客户端。<br>
  The local test build received in-game confirmation. Release compilation, 146,981 offline assertions and 129 English translation entries pass. The movement limitation above remains; this does not verify every race, animation mod or international client.

## 1.6.1.3 — 2026-11-12

- 修复第一人称下，手柄右摇杆转镜头会让坐下、躺下及同类固定循环动作中断的问题。固定姿势期间改用游戏原生的只转镜头分支，保留原有摇杆灵敏度和镜头角度限制。
  Fix gamepad right-stick camera input interrupting sitting, dozing and similar stationary loops in first person. Use the native camera-only rotation path during those poses, retaining stick sensitivity and camera limits.
- 左摇杆和移动键仍交由游戏正常处理；保护无需开启鼠标直控。离开固定姿势或第一人称后恢复正常转身行为。
  Leave left-stick and movement-key input to the game. Protection does not require direct mouse look; normal turning resumes outside fixed poses or first person.
- 新增独立的镜头转身判断保护与故障提示，原有鼠标保护保留。原库地址、配置和内部名称不变。
  Add independent camera-turn protection with a failure status while retaining the existing mouse protection. Keep the repository URL, saved settings and internal plugin name.
- 编译、79,446 项离线断言及 26 项当前客户端原生控制流检查通过；尚待游戏内手柄验证。
  Compilation, 79,446 offline assertions and 26 native control-flow checks pass. Controller behavior still needs in-game verification.

## 1.6.1.2 — 2026-11-12

- 新增逐项中英对照界面：说明为中文后接英文，按钮和短标签并排显示。设置、状态和校准引导均支持；新配置默认使用对照模式，已有语言选择保留，可在 /pov 顶部切换。
  Add paired Chinese/English throughout settings, status messages and calibration. New configurations default to bilingual mode; existing language choices are retained and can be changed at the top of /pov.
- 新配置默认开启隐藏自己的头部与完整头影；保留旧配置中的开关选择，完整头影仍可关闭，游戏需开启自身阴影。
  Enable head hiding and full head shadows by default for new configurations. Preserve saved choices; full shadows can still be disabled and require the game's self-shadow option.
- XMA 正文及 GitHub 首页改为逐段中英对照；插件商店描述也按同样方式排列。
  Pair each Chinese paragraph with English in the XMA description, GitHub main page and plugin-store description.
- 旧清单使用的 logo2.png 同步换成新图标，继续使用现有库地址更新。如果安装器本次会话已缓存旧图，刷新仓库后重新打开；仍未变化时重启游戏。
  Update the legacy logo2.png URL to the new icon, keeping the existing update repository. Refresh the repository and reopen the installer; restart the game if its current session still holds the old image.

## 1.6.1.1 — 2026-11-11

- 设置窗口、校准窗口、启用开关与命令帮助统一使用 **POV+ Enhanced** 名称，商店清单沿用相同名称。
- 新增深蓝/青绿/金色插件图标与发布预览图；左侧为低头身体可见，右侧为第三人称参照和第一人称互动。商店分别使用 512×512 图标与 730×380 预览图。
- 补充适合 XMA 的中英发布介绍、安装说明、原作者署名及 AI 使用说明。国际服仍未验证。
- 仅更新名称、图像和文档，现有相机功能、配置、内部名称 `PovPlus` 与原库更新地址保持不变。

- Use **POV+ Enhanced** consistently in settings, calibration, enable controls and command help, matching the store listing.
- Add a navy/teal/gold icon and release preview. The large panel shows the downward body view; smaller panels compare third-person and first-person interaction. Store assets use a 512×512 icon and 730×380 preview.
- Include bilingual XMA-ready descriptions, installation steps, upstream credits and AI-use information. International clients remain unverified.
- Branding, artwork and documentation only; camera behavior, saved settings, internal name `PovPlus` and the existing update repository remain unchanged.

## 1.6.1.0 — 2026-11-11

- 新增首次使用视点校准：新配置在角色与相机就绪后自动进入第三人称，打开独立浮窗并显示实时视点标记；`/pov` 顶部提供重新进入按钮。
- 用参考 FF14 官方中原之民形象重绘的正面、侧面插图，说明将视点放在两眼之间的鼻梁表面。支持三轴拖动、直接输入和 0.001 微调，所有引导文字提供中英版本。
- 校准期间暂停相机绑定、鼠标直控与头部隐藏。偏移先存为草稿，保存才生效，取消/关闭或离开正常游戏场景放弃未保存的调整；结束后保持第三人称。
- 新配置及近裁剪重置值为 **0.015**，仍允许手动设为 0.001。已有用户的偏移、NearPlane 和其他设置保留，升级不自动弹出引导。
- 对 Dalamud CN 15.0.4.0 / API 15 编译。沿用原安装仓库、内部名称和更新地址；新增流程尚待游戏内验证。

- Add first-use viewpoint calibration: new configurations enter third person once the character and camera are ready, with a separate window and live viewpoint marker. Reopen from the top of `/pov`.
- Add front/side illustrations redrawn from the official FFXIV Midlander character reference, showing the nose-bridge surface between the eyes. Three-axis dragging, typed values and 0.001 fine steps; fully bilingual instructions.
- Pause camera binding, direct mouse look and head hiding during calibration. Offsets remain a draft until saved; cancel, close or leaving normal gameplay discards unsaved edits. Stay in third person afterward.
- Default/reset NearPlane is **0.015**; 0.001 remains available. Preserve existing offsets, NearPlane and other settings, without automatically interrupting existing users on upgrade.
- Build against Dalamud CN 15.0.4.0 / API 15. Keep the original repository URL, internal name and update links. The new workflow still needs in-game verification.

## 1.6.0.1 — 2026-11-10

- 修复国服更新后因旧游戏日期限制而无法加载的问题。`ApplicableVersion` 改为 `any`，保留 Dalamud API 15 要求和现有原生接口检查，后续普通小更新不再仅因日期变化而被拦截。
- 对国服 `2026.11.03.0000.0000` / Dalamud `15.0.3.9` 重新编译与验证；19 处签名、头影绘制路径、固定姿势鼠标输入、近对象距离判断及参考类型布局通过静态核对。
- 原有第一人称功能和配置保持一致，未新增功能。78,834 项离线断言通过；尚未进行本次更新后的游戏内复测。
- 发布脚本从插件清单读取 API 级别和更新说明，避免新版本仍显示旧版本说明。

- Fix loading after the CN game update by changing `ApplicableVersion` to `any`. Keep Dalamud API 15 and existing native-interface checks; ordinary updates are no longer blocked solely by a changed game date.
- Rebuild and validate against CN `2026.11.03.0000.0000` / Dalamud `15.0.3.9`: 19 signatures, head-shadow paths, stationary mouse input, near-object distance behavior and reference layouts checked offline.
- Preserve existing first-person behavior and configuration. All 78,834 offline assertions passed; no in-game retest after this update has been performed.
- Read release API level and changelog from the plugin manifest during packaging.

## 1.6.0.0 — 2026-11-08

首个公开增强版，包含此前个人版已验证的功能，并添加语言选择与公开发布流程。

- 设置支持自动、简体中文、英文，包含帮助和运行状态，切换即时生效。
- 保留头部显隐过渡、可选完整头影、软转头限位、限位后前伸/侧伸及同步额外转角。
- 保留鼠标直控、左键自由观察、快捷键呼出鼠标，以及普通右键和直控的固定姿势保护。
- 保留三轴动画跟随关联度、登录初始化修复、NearPlane 0.001 和可选近处物体/外观/自身特效处理。
- 添加中英安装与构建说明、完整可构建源码、回归检查、安装器仓库清单与发布包。

First public Enhanced release, carrying forward the established personal-build features and adding localization and public distribution.

- Immediate Auto / Simplified Chinese / English selection for settings, help and runtime status.
- Head transitions, optional complete head shadows, soft look limits, forward/side leaning with blended extra rotation.
- Direct mouse look, LMB free look, cursor-release hotkey, and stationary-pose protection for both ordinary RMB and direct input.
- Independent head-animation weights, login initialization fixes, NearPlane 0.001 and optional close-up object/detail/self-effect handling.
- Bilingual installation/build docs, complete buildable source, regressions, custom repository manifest and release packages.

Compatibility / 兼容基线: CN `2026.10.06.0000.0000`, Dalamud API 15 / 15.0.3.8, Windows x64 / .NET 10. Offline validation is recorded in `docs/VALIDATION.md`; it does not replace in-game compatibility testing.
