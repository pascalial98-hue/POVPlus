using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using Newtonsoft.Json;

namespace PovPlus;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public bool HoverDemosEnabled = true;
    public bool ShowPerspectiveIndicator;
    // Interface preference only. The preset contract intentionally excludes the quick panel.
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<string>? StudioFavorites { get; set; }
    public PluginLanguage Language = PluginLanguage.Bilingual;
    public List<CameraPreset> Presets { get; set; } = new();
    public bool ShoulderCycleEnabled;
    public bool HybridWheelEnabled;
    public bool HybridWheelGuard;
    public bool HybridStopAtShoulder;
    public bool ShoulderOnMove;
    public bool PauseShoulderOnMoveInCombat = true;
    public bool ShoulderOnMount;
    public bool ShoulderMountThirdPersonOnly;
    public bool ShoulderMountInheritDistance;
    public bool ShoulderMountReturnDistance;
    public bool MountedFreeLookAutoReturn = true;
    public bool ThirdPersonFramingEnabled;
    public float ThirdPersonLeadPercent = ThirdPersonFraming.DefaultPercent;
    public float ThirdPersonReturnSeconds = ThirdPersonFraming.DefaultReturn;
    public bool ImmersiveThirdPersonEnabled = false;
    public bool ImmersiveShoulderEnabled = false;
    public ImmersiveAlgorithmMode ImmersiveMode = ImmersiveAlgorithmMode.BasePlusBlm;
    public ImmersiveMotionStyle ImmersiveStyle = ImmersiveMotionStyle.Natural;
    public float ImmersiveThirdPersonStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
    public float ImmersiveShoulderStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
    public float ImmersiveGentleThirdPersonStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
    public float ImmersiveGentleShoulderStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
    public float ImmersiveNaturalThirdPersonStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
    public float ImmersiveNaturalShoulderStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
    public float ImmersiveStrongThirdPersonStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
    public float ImmersiveStrongShoulderStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
    public bool ImmersiveStyleStrengthsInitialized;
    public float ImmersiveSoftnessMs = ImmersiveMotionDefaults.DefaultSoftnessMs;
    public bool ImmersiveAttenuateOnTurn = true;
    public bool ImmersiveAttenuateInCombat = true;

    internal static ImmersiveMotionStyle NormalizeImmersiveStyle(ImmersiveMotionStyle style) =>
        Enum.IsDefined(style) ? style : ImmersiveMotionStyle.Natural;

    internal static float SanitizeImmersiveStrength(float value) => float.IsFinite(value)
        ? Math.Clamp(value, ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent)
        : ImmersiveMotionDefaults.DefaultStrengthPercent;

    internal (float ThirdPerson, float Shoulder) GetImmersiveStyleStrengths(ImmersiveMotionStyle style) =>
        NormalizeImmersiveStyle(style) switch
        {
            ImmersiveMotionStyle.Gentle => (ImmersiveGentleThirdPersonStrength, ImmersiveGentleShoulderStrength),
            ImmersiveMotionStyle.Strong => (ImmersiveStrongThirdPersonStrength, ImmersiveStrongShoulderStrength),
            _ => (ImmersiveNaturalThirdPersonStrength, ImmersiveNaturalShoulderStrength),
        };

    internal void SetImmersiveStyleStrengths(ImmersiveMotionStyle style, float thirdPerson, float shoulder)
    {
        var tp = SanitizeImmersiveStrength(thirdPerson);
        var sh = SanitizeImmersiveStrength(shoulder);
        switch (NormalizeImmersiveStyle(style))
        {
            case ImmersiveMotionStyle.Gentle:
                ImmersiveGentleThirdPersonStrength = tp;
                ImmersiveGentleShoulderStrength = sh;
                break;
            case ImmersiveMotionStyle.Strong:
                ImmersiveStrongThirdPersonStrength = tp;
                ImmersiveStrongShoulderStrength = sh;
                break;
            default:
                ImmersiveNaturalThirdPersonStrength = tp;
                ImmersiveNaturalShoulderStrength = sh;
                break;
        }
    }

    private void SanitizeImmersiveStyleSlots()
    {
        ImmersiveGentleThirdPersonStrength = SanitizeImmersiveStrength(ImmersiveGentleThirdPersonStrength);
        ImmersiveGentleShoulderStrength = SanitizeImmersiveStrength(ImmersiveGentleShoulderStrength);
        ImmersiveNaturalThirdPersonStrength = SanitizeImmersiveStrength(ImmersiveNaturalThirdPersonStrength);
        ImmersiveNaturalShoulderStrength = SanitizeImmersiveStrength(ImmersiveNaturalShoulderStrength);
        ImmersiveStrongThirdPersonStrength = SanitizeImmersiveStrength(ImmersiveStrongThirdPersonStrength);
        ImmersiveStrongShoulderStrength = SanitizeImmersiveStrength(ImmersiveStrongShoulderStrength);
    }

    private void LoadActiveImmersiveStyleStrengths()
    {
        var (tp, sh) = GetImmersiveStyleStrengths(ImmersiveStyle);
        ImmersiveThirdPersonStrength = SanitizeImmersiveStrength(tp);
        ImmersiveShoulderStrength = SanitizeImmersiveStrength(sh);
    }

    internal void EnsureImmersiveStyleStrengthsInitialized()
    {
        ImmersiveStyle = NormalizeImmersiveStyle(ImmersiveStyle);
        SanitizeImmersiveStyleSlots();
        if (!ImmersiveStyleStrengthsInitialized)
        {
            ImmersiveThirdPersonStrength = SanitizeImmersiveStrength(ImmersiveThirdPersonStrength);
            ImmersiveShoulderStrength = SanitizeImmersiveStrength(ImmersiveShoulderStrength);
            SetImmersiveStyleStrengths(ImmersiveStyle, ImmersiveThirdPersonStrength, ImmersiveShoulderStrength);
            ImmersiveStyleStrengthsInitialized = true;
            return;
        }
        LoadActiveImmersiveStyleStrengths();
    }

    internal void SyncCurrentImmersiveStyleStrengths()
    {
        ImmersiveStyle = NormalizeImmersiveStyle(ImmersiveStyle);
        SanitizeImmersiveStyleSlots();
        ImmersiveThirdPersonStrength = SanitizeImmersiveStrength(ImmersiveThirdPersonStrength);
        ImmersiveShoulderStrength = SanitizeImmersiveStrength(ImmersiveShoulderStrength);
        SetImmersiveStyleStrengths(ImmersiveStyle, ImmersiveThirdPersonStrength, ImmersiveShoulderStrength);
        ImmersiveStyleStrengthsInitialized = true;
    }

    internal void SelectImmersiveStyle(ImmersiveMotionStyle next)
    {
        SyncCurrentImmersiveStyleStrengths();
        ImmersiveStyle = NormalizeImmersiveStyle(next);
        LoadActiveImmersiveStyleStrengths();
    }

    public void ResetImmersiveCameraDefaults()
    {
        ImmersiveThirdPersonEnabled = false;
        ImmersiveShoulderEnabled = false;
        ImmersiveMode = ImmersiveAlgorithmMode.BasePlusBlm;
        ImmersiveAttenuateOnTurn = true;
        ImmersiveAttenuateInCombat = true;
        ResetImmersiveStyleDefaults();
    }

    internal void ResetImmersiveStyleDefaults()
    {
        ImmersiveStyle = ImmersiveMotionStyle.Natural;
        ImmersiveThirdPersonStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
        ImmersiveShoulderStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
        ImmersiveGentleThirdPersonStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
        ImmersiveGentleShoulderStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
        ImmersiveNaturalThirdPersonStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
        ImmersiveNaturalShoulderStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
        ImmersiveStrongThirdPersonStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
        ImmersiveStrongShoulderStrength = ImmersiveMotionDefaults.DefaultStrengthPercent;
        ImmersiveStyleStrengthsInitialized = true;
        ImmersiveSoftnessMs = ImmersiveMotionDefaults.DefaultSoftnessMs;
    }

    internal ImmersiveMotionSettings BuildImmersiveSettings(bool shoulder)
    {
        var style = Enum.IsDefined(ImmersiveStyle) ? ImmersiveStyle : ImmersiveMotionStyle.Natural;
        var rawStrength = shoulder ? ImmersiveShoulderStrength : ImmersiveThirdPersonStrength;
        var strength = float.IsFinite(rawStrength)
            ? Math.Clamp(rawStrength, ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent)
            : ImmersiveMotionDefaults.DefaultStrengthPercent;
        var softness = float.IsFinite(ImmersiveSoftnessMs)
            ? Math.Clamp(ImmersiveSoftnessMs, ImmersiveMotionDefaults.MinSoftnessMs, ImmersiveMotionDefaults.MaxSoftnessMs)
            : ImmersiveMotionDefaults.DefaultSoftnessMs;
        return new ImmersiveMotionSettings(style, strength, softness, ImmersiveAttenuateOnTurn, ImmersiveAttenuateInCombat);
    }

    internal BlmMotionSettings BuildBlmMotionSettings(bool shoulder)
    {
        var immersive = BuildImmersiveSettings(shoulder);
        var mode = ImmersiveMotionRouter.NormalizeMode(ImmersiveMode);
        return new BlmMotionSettings(
            mode,
            immersive.Style,
            immersive.StrengthPercent,
            immersive.SoftnessMs,
            immersive.AttenuateOnTurn,
            immersive.AttenuateInCombat,
            JobStyleModifier: true);
    }
    // The shared profile keeps its original flat keys in both Dalamud and preset files.
    [JsonIgnore] internal readonly MountProfiles Mounts = new();
    public Dictionary<ushort, MountProfile> MountOverrides
    {
        get => Mounts.Saved;
        set => Mounts.Saved = value ?? new();
    }
    public bool ShoulderFlightFramingEnabled { get => Mounts.Shared.ShoulderFlightFramingEnabled; set => Mounts.Shared.ShoulderFlightFramingEnabled = value; }
    public FlightReticleMode ShoulderFlightReticle { get => Mounts.Shared.ShoulderFlightReticle; set => Mounts.Shared.ShoulderFlightReticle = value; }
    public float ShoulderFlightHorizontalPercent { get => Mounts.Shared.ShoulderFlightHorizontalPercent; set => Mounts.Shared.ShoulderFlightHorizontalPercent = value; }
    public float ShoulderFlightVerticalPercent { get => Mounts.Shared.ShoulderFlightVerticalPercent; set => Mounts.Shared.ShoulderFlightVerticalPercent = value; }
    public float ShoulderFlightFramingSeconds { get => Mounts.Shared.ShoulderFlightFramingSeconds; set => Mounts.Shared.ShoulderFlightFramingSeconds = value; }
    public float ShoulderFlightLevelPercent { get => Mounts.Shared.ShoulderFlightLevelPercent; set => Mounts.Shared.ShoulderFlightLevelPercent = value; }
    public float ShoulderFlightAimPercent { get => Mounts.Shared.ShoulderFlightAimPercent; set => Mounts.Shared.ShoulderFlightAimPercent = value; }
    public float ShoulderFlightPullback { get => Mounts.Shared.ShoulderFlightPullback; set => Mounts.Shared.ShoulderFlightPullback = value; }
    public bool ShoulderFlightMotionEnabled { get => Mounts.Shared.ShoulderFlightMotionEnabled; set => Mounts.Shared.ShoulderFlightMotionEnabled = value; }
    public float ShoulderFlightSwayPercent { get => Mounts.Shared.ShoulderFlightSwayPercent; set => Mounts.Shared.ShoulderFlightSwayPercent = value; }
    public float ShoulderFlightBankDegrees { get => Mounts.Shared.ShoulderFlightBankDegrees; set => Mounts.Shared.ShoulderFlightBankDegrees = value; }
    public float ShoulderFlightWeatherPercent { get => Mounts.Shared.ShoulderFlightWeatherPercent; set => Mounts.Shared.ShoulderFlightWeatherPercent = value; }
    public float ShoulderGlideBlurPercent { get => Mounts.Shared.ShoulderGlideBlurPercent; set => Mounts.Shared.ShoulderGlideBlurPercent = value; }
    public float ShoulderGlideVibrationPercent { get => Mounts.Shared.ShoulderGlideVibrationPercent; set => Mounts.Shared.ShoulderGlideVibrationPercent = value; }
    public bool ShoulderGlideFovEnabled { get => Mounts.Shared.ShoulderGlideFovEnabled; set => Mounts.Shared.ShoulderGlideFovEnabled = value; }
    public float ShoulderGlideFovDegrees { get => Mounts.Shared.ShoulderGlideFovDegrees; set => Mounts.Shared.ShoulderGlideFovDegrees = value; }
    public float ShoulderGlideEnterDelay { get => Mounts.Shared.ShoulderGlideEnterDelay; set => Mounts.Shared.ShoulderGlideEnterDelay = value; }
    public float ShoulderGlideEnterSeconds { get => Mounts.Shared.ShoulderGlideEnterSeconds; set => Mounts.Shared.ShoulderGlideEnterSeconds = value; }
    public float ShoulderGlideExitDelay { get => Mounts.Shared.ShoulderGlideExitDelay; set => Mounts.Shared.ShoulderGlideExitDelay = value; }
    public float ShoulderGlideExitSeconds { get => Mounts.Shared.ShoulderGlideExitSeconds; set => Mounts.Shared.ShoulderGlideExitSeconds = value; }
    public ShoulderProfile MountedShoulder { get => Mounts.Shared.MountedShoulder; set => Mounts.Shared.MountedShoulder = value; }
    private ShoulderCombatSettings combatShoulder = new();
    public ShoulderCombatSettings CombatShoulder
    {
        get => combatShoulder;
        set => combatShoulder = value ?? new ShoulderCombatSettings();
    }
    // Preserve the walking profile's original JSON keys and saved wheel position.
    internal readonly ShoulderProfile WalkingShoulder = new();
    public float ShoulderSide { get => WalkingShoulder.Side; set => WalkingShoulder.Side = value; }
    public float ShoulderHeight { get => WalkingShoulder.Height; set => WalkingShoulder.Height = value; }
    public float ShoulderDistance { get => WalkingShoulder.Distance; set => WalkingShoulder.Distance = value; }
    public float ShoulderMinDistance { get => WalkingShoulder.MinDistance; set => WalkingShoulder.MinDistance = value; }
    public float ShoulderMaxDistance { get => WalkingShoulder.MaxDistance; set => WalkingShoulder.MaxDistance = value; }
    public bool ShoulderSpeedZoomEnabled { get => WalkingShoulder.SpeedZoomEnabled; set => WalkingShoulder.SpeedZoomEnabled = value; }
    public float ShoulderSpeedZoomDistance { get => WalkingShoulder.SpeedZoomDistance; set => WalkingShoulder.SpeedZoomDistance = value; }
    public float ShoulderSpeedZoomEnterSeconds { get => WalkingShoulder.SpeedZoomEnterSeconds; set => WalkingShoulder.SpeedZoomEnterSeconds = value; }
    public float ShoulderSpeedZoomExitSeconds { get => WalkingShoulder.SpeedZoomExitSeconds; set => WalkingShoulder.SpeedZoomExitSeconds = value; }
    public float PerspectiveTransitionSeconds = ShoulderPerspectiveBlend.DefaultDuration;
    [JsonProperty("ShoulderEntryTime")]
    private float LegacyShoulderEntryTime
    {
        set { if (value == 0) PerspectiveTransitionSeconds = 0; }
    }
    public float ShoulderLag { get => WalkingShoulder.Lag; set => WalkingShoulder.Lag = value; }
    public float ShoulderMaxLag { get => WalkingShoulder.MaxLag; set => WalkingShoulder.MaxLag = value; }
    public float ShoulderVerticalLagPercent { get => WalkingShoulder.VerticalLagPercent; set => WalkingShoulder.VerticalLagPercent = value; }
    // Null distinguishes pre-guide configurations from new/pending installations.
    public bool? HasSeenCalibrationGuide;
    public bool FirstPersonHideHead = true;
    public bool FirstPersonFullHeadShadow = true;
    public bool FirstPersonDelayHeadHide = true;
    public float FirstPersonHeadHideDistance = HeadHideTransition.DefaultDistance;
    public float FirstPersonHeadShowDistance = HeadHideTransition.DefaultShowDistance;
    public bool FirstPersonLimitLook = true;
    public bool FirstPersonBodyRelativeLook = false;
    public float FirstPersonSpeedFovDegrees;
    public bool FirstPersonSoftLimits = true;
    public float FirstPersonSoftZoneDegrees = 12f;
    public bool FirstPersonPreserveHair = false;
    public bool FirstPersonPreserveEars = false;
    public float FirstPersonDetailHideRadius = 0.25f;
    public bool FirstPersonReduceSelfVfx = false;
    public float FirstPersonVfxRadius = 1.2f;
    public float FirstPersonVfxOpacity = 0.25f;
    public float FirstPersonYawDegrees = 80f;
    public float FirstPersonLookUpDegrees = 60f;
    public float FirstPersonLookDownDegrees = 75f;
    public bool FirstPersonLookDownLean = true;
    public float FirstPersonLeanForward = LookDownLean.DefaultForward;
    public float FirstPersonLeanSide = LookDownLean.DefaultSide;
    public float FirstPersonLeanSensitivity = BoundaryLookAxis.DefaultSensitivity;
    public float FirstPersonLeanExtraDownDegrees = 10f;
    public float FirstPersonLeanExtraSideDegrees = 10f;
    public bool FirstPersonMouseLook = false;
    public bool FirstPersonMouseLookOnEntry = true;
    public bool FirstPersonKeepNearObjects = false;
    public int FirstPersonCursorKey = MouseLookKeys.DefaultKey;
    public int FirstPersonCursorModifiers = 0;
    public bool FirstPersonCursorToggle = false;

	public float MinFovValue = 1f;

	public bool SETTINGS_ShowCameraLocation;

	public float SETTINGS_CameraOffsetX = 0f;

	public float SETTINGS_CameraOffsetY = 0f;

	public float SETTINGS_CameraOffsetZ = 0f;

	public float SETTINGS_CameraDeadZone = 0f;

	public float Setting_FOV = 0.75f;

	public bool Setting_ModEnabled = true;

	public bool Setting_FirstPersonOnly = false;

	public bool Setting_ShowBody = true;

	public bool Setting_RotateWithplayer = false;

	public bool Setting_GposeEnabled = false;

	public bool Settings_PitchEnabled = false;

	public bool Settings_RollEnabled = false;

	public bool RotationBindBoolYaw_X = false;

	public float MountOffsetYawRadians = (float)Math.PI / 2f;

	public float MountOffsetPitchRadians = 0f;

	public float MountOffsetRollRadians = 0f;

	public float Settings_YawSmoothing = 60f;

	public float Settings_PitchSmoothing = 60f;

	public float Settings_RollSmoothing = 60f;

    public float HeadYawWeight = 100f;
    public float HeadPitchWeight = 100f;
    public float HeadRollWeight = 100f;

	public int CameraRotationYawBind = 0;

	public int CameraRotationPitchBind = 1;

	public int CameraRotationRollBind = 2;

	public int BindBone_Rotation = 1;

	public int BindBone_Location = 1;

	public bool CameraRotationYawInvert = false;

	public bool CameraRotationPitchInvert = false;

	public bool CameraRotationRollInvert = false;

	public float BoneYawOffsetRadians = (float)Math.PI / 2f;

	public bool SwapMountPitchAndRoll = false;

	public float MountOffsetYawDegrees = 90f;

	public float MountOffsetPitchDegrees = 0f;

	public float MountOffsetRollDegrees = 0f;

	public bool EnableRotationSmoothing = true;

	public float RotationSmoothing = 0.92f;

	public float DeadzoneDegrees = 1.8f;

	public bool PitchEnabled;

	public bool YawEnabled;

	public bool RollEnabled;

	public float CameraTiltOffset;

    // Small values preserve nearby clothing but may break particle occlusion.
    public float CameraNearPlane = NearPlanePatch.Default;

	public int Version { get; set; } = 0;

	public bool IsConfigWindowMovable { get; set; } = true;

	public bool SomePropertyToBeSavedAndWithADefault { get; set; } = true;

	public bool TestVar1 { get; set; } = true;

	public float DeadzoneRadians => DeadzoneDegrees * ((float)Math.PI / 180f);

	public void Save()
	{
		Mounts.RememberChanges();
		Service.PluginInterface.SavePluginConfig(this);
	}
}
