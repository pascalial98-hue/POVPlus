using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace PovPlus;

public sealed class CameraPreset
{
    public string Name { get; set; } = "";
    public JObject Settings { get; set; } = new();
}

internal static class CameraPresets
{
    internal const int MaxNameLength = 48, MaxCount = 100;
    private const long MaxFileBytes = 1024 * 1024;
    private const string Format = "POVPlus.CameraPresets";
    private const int Version = 1;
    private static readonly PresetContract Contract = new();
    private static readonly JsonLoadSettings LoadSettings = new() { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error };

    // Keep legacy configuration keys and scope exports to camera settings.
    private sealed class PresetContract : DefaultContractResolver
    {
        private static readonly HashSet<string> Included = new(StringComparer.Ordinal)
        {
            nameof(Configuration.SETTINGS_CameraOffsetX), nameof(Configuration.SETTINGS_CameraOffsetY),
            nameof(Configuration.SETTINGS_CameraOffsetZ), nameof(Configuration.CameraTiltOffset),
            nameof(Configuration.Setting_FOV), nameof(Configuration.FirstPersonSpeedFovDegrees), nameof(Configuration.CameraNearPlane),
            nameof(Configuration.Setting_FirstPersonOnly), nameof(Configuration.Setting_GposeEnabled),
            nameof(Configuration.YawEnabled), nameof(Configuration.PitchEnabled), nameof(Configuration.RollEnabled),
            nameof(Configuration.HeadYawWeight), nameof(Configuration.HeadPitchWeight), nameof(Configuration.HeadRollWeight),
            nameof(Configuration.Settings_YawSmoothing), nameof(Configuration.Settings_PitchSmoothing), nameof(Configuration.Settings_RollSmoothing),
            nameof(Configuration.FirstPersonBodyRelativeLook), nameof(Configuration.FirstPersonMouseLook),
            nameof(Configuration.FirstPersonMouseLookOnEntry),
            nameof(Configuration.FirstPersonLimitLook), nameof(Configuration.FirstPersonSoftLimits), nameof(Configuration.FirstPersonSoftZoneDegrees),
            nameof(Configuration.FirstPersonYawDegrees), nameof(Configuration.FirstPersonLookUpDegrees), nameof(Configuration.FirstPersonLookDownDegrees),
            nameof(Configuration.FirstPersonLookDownLean), nameof(Configuration.FirstPersonLeanForward), nameof(Configuration.FirstPersonLeanSide),
            nameof(Configuration.FirstPersonLeanSensitivity), nameof(Configuration.FirstPersonLeanExtraDownDegrees), nameof(Configuration.FirstPersonLeanExtraSideDegrees),
            nameof(Configuration.FirstPersonHideHead), nameof(Configuration.FirstPersonFullHeadShadow), nameof(Configuration.FirstPersonDelayHeadHide),
            nameof(Configuration.FirstPersonHeadHideDistance), nameof(Configuration.FirstPersonHeadShowDistance), nameof(Configuration.FirstPersonPreserveHair),
            nameof(Configuration.FirstPersonPreserveEars), nameof(Configuration.FirstPersonDetailHideRadius), nameof(Configuration.FirstPersonKeepNearObjects),
            nameof(Configuration.FirstPersonReduceSelfVfx), nameof(Configuration.FirstPersonVfxRadius), nameof(Configuration.FirstPersonVfxOpacity),
            nameof(Configuration.ShoulderCycleEnabled), nameof(Configuration.HybridWheelEnabled),
            nameof(Configuration.HybridWheelGuard), nameof(Configuration.HybridStopAtShoulder),
            nameof(Configuration.ShoulderOnMove),
            nameof(Configuration.PauseShoulderOnMoveInCombat),
            nameof(Configuration.ShoulderOnMount), nameof(Configuration.ShoulderMountThirdPersonOnly),
            nameof(Configuration.ShoulderMountInheritDistance), nameof(Configuration.ShoulderMountReturnDistance),
            nameof(Configuration.MountedFreeLookAutoReturn),
            nameof(Configuration.PerspectiveTransitionSeconds),
            nameof(Configuration.ThirdPersonFramingEnabled), nameof(Configuration.ThirdPersonLeadPercent),
            nameof(Configuration.ThirdPersonReturnSeconds),
            nameof(Configuration.ImmersiveThirdPersonEnabled), nameof(Configuration.ImmersiveShoulderEnabled),
            nameof(Configuration.ImmersiveMode),
            nameof(Configuration.ImmersiveStyle), nameof(Configuration.ImmersiveThirdPersonStrength),
            nameof(Configuration.ImmersiveShoulderStrength),
            nameof(Configuration.ImmersiveGentleThirdPersonStrength), nameof(Configuration.ImmersiveGentleShoulderStrength),
            nameof(Configuration.ImmersiveNaturalThirdPersonStrength), nameof(Configuration.ImmersiveNaturalShoulderStrength),
            nameof(Configuration.ImmersiveStrongThirdPersonStrength), nameof(Configuration.ImmersiveStrongShoulderStrength),
            nameof(Configuration.ImmersiveSoftnessMs),
            nameof(Configuration.ImmersiveAttenuateOnTurn), nameof(Configuration.ImmersiveAttenuateInCombat),
            nameof(Configuration.ShoulderSide), nameof(Configuration.ShoulderHeight), nameof(Configuration.ShoulderDistance),
            nameof(Configuration.ShoulderMinDistance), nameof(Configuration.ShoulderMaxDistance), nameof(Configuration.ShoulderSpeedZoomEnabled),
            nameof(Configuration.ShoulderSpeedZoomDistance), nameof(Configuration.ShoulderSpeedZoomEnterSeconds),
            nameof(Configuration.ShoulderSpeedZoomExitSeconds), nameof(Configuration.ShoulderLag), nameof(Configuration.ShoulderMaxLag),
            nameof(Configuration.ShoulderVerticalLagPercent), nameof(Configuration.MountedShoulder), nameof(Configuration.CombatShoulder),
            nameof(Configuration.ShoulderFlightFramingEnabled), nameof(Configuration.ShoulderFlightHorizontalPercent),
            nameof(Configuration.ShoulderFlightVerticalPercent), nameof(Configuration.ShoulderFlightFramingSeconds),
            nameof(Configuration.ShoulderFlightLevelPercent), nameof(Configuration.ShoulderFlightAimPercent),
            nameof(Configuration.ShoulderFlightPullback), nameof(Configuration.ShoulderFlightReticle),
            nameof(Configuration.ShoulderFlightMotionEnabled), nameof(Configuration.ShoulderFlightSwayPercent), nameof(Configuration.ShoulderFlightBankDegrees),
            nameof(Configuration.ShoulderFlightWeatherPercent),
            nameof(Configuration.ShoulderGlideBlurPercent), nameof(Configuration.ShoulderGlideVibrationPercent),
            nameof(Configuration.ShoulderGlideFovEnabled), nameof(Configuration.ShoulderGlideFovDegrees), nameof(Configuration.ShoulderGlideEnterDelay),
            nameof(Configuration.ShoulderGlideEnterSeconds), nameof(Configuration.ShoulderGlideExitDelay), nameof(Configuration.ShoulderGlideExitSeconds)
        };

        protected override IList<JsonProperty> CreateProperties(Type type, MemberSerialization memberSerialization)
        {
            var properties = base.CreateProperties(type, memberSerialization);
            return type == typeof(Configuration)
                ? properties.Where(property => Included.Contains(property.UnderlyingName!)).ToList()
                : properties;
        }
    }

    private static JsonSerializer Serializer() => new()
    {
        ContractResolver = Contract,
        MissingMemberHandling = MissingMemberHandling.Error,
        ObjectCreationHandling = ObjectCreationHandling.Replace,
        MetadataPropertyHandling = MetadataPropertyHandling.Ignore
    };

    internal static JObject Capture(Configuration source) => JObject.FromObject(source, Serializer());

    // Saved settings are replaced on edit. Cache their effective values only for the
    // UI badge, never for validation or application, and keep the original JSON intact.
    private static readonly ConditionalWeakTable<JObject, JToken> ComparisonCache = new();

    internal static bool Matches(JObject current, JObject? settings)
    {
        if (settings == null) return false;
        var effective = ComparisonCache.GetValue(settings, static saved =>
        {
            try
            {
                var normalized = Normalize(saved);
                return JToken.DeepEquals(saved, normalized) ? saved : normalized;
            }
            catch (Exception e) when (e is InvalidDataException or JsonException or OverflowException
                or FormatException or InvalidCastException or ArgumentException)
            {
                // A damaged local entry must not prevent opening the rest of the list.
                return JValue.CreateNull();
            }
        });
        return JToken.DeepEquals(current, effective);
    }

    internal static void Apply(Configuration target, JObject settings)
    {
        using var reader = Normalize(settings).CreateReader();
        Serializer().Populate(reader, target);
        target.Mounts.Refresh();
        target.ImmersiveStyleStrengthsInitialized = true;
        target.EnsureImmersiveStyleStrengthsInitialized();
    }

    private static JObject Normalize(JObject settings)
    {
        var cloned = false;
        if (settings["ShoulderEntryTime"] is { } legacyTime)
        {
            if (legacyTime.Type is not (JTokenType.Integer or JTokenType.Float) || !float.IsFinite(legacyTime.Value<float>()))
                throw new InvalidDataException("Invalid camera settings.");
            settings = (JObject)settings.DeepClone();
            cloned = true;
            settings.Remove("ShoulderEntryTime");
            settings[nameof(Configuration.PerspectiveTransitionSeconds)] ??=
                legacyTime.Value<float>() == 0 ? 0 : ShoulderPerspectiveBlend.DefaultDuration;
        }
        var strippedLegacyJobStyle = false;
        if (settings["ImmersiveBlmJobStyle"] is { } legacyJobStyle)
        {
            if (legacyJobStyle.Type != JTokenType.Boolean)
                throw new InvalidDataException("Invalid camera settings.");
            if (!cloned) settings = (JObject)settings.DeepClone();
            settings.Remove("ImmersiveBlmJobStyle");
            strippedLegacyJobStyle = true;
        }
        var defaults = Capture(new Configuration());
        if ((!settings.HasValues && !strippedLegacyJobStyle) || !MatchesShape(settings, defaults))
            throw new InvalidDataException("Invalid camera settings.");
        var config = settings.ToObject<Configuration>(Serializer())!;
        config.SETTINGS_CameraOffsetX = CalibrationState.Offset(config.SETTINGS_CameraOffsetX);
        config.SETTINGS_CameraOffsetY = CalibrationState.Offset(config.SETTINGS_CameraOffsetY);
        config.SETTINGS_CameraOffsetZ = CalibrationState.Offset(config.SETTINGS_CameraOffsetZ);
        config.CameraTiltOffset = Math.Clamp(config.CameraTiltOffset, -3, 3);
        config.Setting_FOV = Math.Clamp(config.Setting_FOV, 0, 5);
        config.FirstPersonSpeedFovDegrees = FirstPersonSpeedFov.Sanitize(config.FirstPersonSpeedFovDegrees);
        config.CameraNearPlane = NearPlanePatch.Sanitize(config.CameraNearPlane);
        config.PerspectiveTransitionSeconds = ShoulderPerspectiveBlend.SanitizeDuration(config.PerspectiveTransitionSeconds);
        config.MountedShoulder.RiderStabilityPercent = ShoulderRig.Bound(config.MountedShoulder.RiderStabilityPercent, 0, 100, 0);
        config.MountedShoulder.RiderLateralStabilityPercent = ShoulderRig.Bound(config.MountedShoulder.RiderLateralStabilityPercent, 0, 100, 0);
        config.ShoulderFlightWeatherPercent = ShoulderRig.Bound(config.ShoulderFlightWeatherPercent, 0, 100, 0);
        config.ShoulderGlideBlurPercent = ShoulderRig.Bound(config.ShoulderGlideBlurPercent, 0, 100, 0);
        config.ShoulderGlideVibrationPercent = ShoulderRig.Bound(config.ShoulderGlideVibrationPercent, 0, 100, 0);
        config.ThirdPersonLeadPercent = ShoulderRig.Bound(config.ThirdPersonLeadPercent, 0, ThirdPersonFraming.MaxPercent, ThirdPersonFraming.DefaultPercent);
        config.ThirdPersonReturnSeconds = ShoulderRig.Bound(config.ThirdPersonReturnSeconds, ThirdPersonFraming.MinReturn,
            ThirdPersonFraming.MaxReturn, ThirdPersonFraming.DefaultReturn);
        config.ImmersiveMode = ImmersiveMotionRouter.NormalizeMode(config.ImmersiveMode);
        config.ImmersiveStyle = Configuration.NormalizeImmersiveStyle(config.ImmersiveStyle);
        config.ImmersiveThirdPersonStrength = ShoulderRig.Bound(config.ImmersiveThirdPersonStrength,
            ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent, ImmersiveMotionDefaults.DefaultStrengthPercent);
        config.ImmersiveShoulderStrength = ShoulderRig.Bound(config.ImmersiveShoulderStrength,
            ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent, ImmersiveMotionDefaults.DefaultStrengthPercent);
        config.ImmersiveGentleThirdPersonStrength = ShoulderRig.Bound(config.ImmersiveGentleThirdPersonStrength,
            ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent, ImmersiveMotionDefaults.DefaultStrengthPercent);
        config.ImmersiveGentleShoulderStrength = ShoulderRig.Bound(config.ImmersiveGentleShoulderStrength,
            ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent, ImmersiveMotionDefaults.DefaultStrengthPercent);
        config.ImmersiveNaturalThirdPersonStrength = ShoulderRig.Bound(config.ImmersiveNaturalThirdPersonStrength,
            ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent, ImmersiveMotionDefaults.DefaultStrengthPercent);
        config.ImmersiveNaturalShoulderStrength = ShoulderRig.Bound(config.ImmersiveNaturalShoulderStrength,
            ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent, ImmersiveMotionDefaults.DefaultStrengthPercent);
        config.ImmersiveStrongThirdPersonStrength = ShoulderRig.Bound(config.ImmersiveStrongThirdPersonStrength,
            ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent, ImmersiveMotionDefaults.DefaultStrengthPercent);
        config.ImmersiveStrongShoulderStrength = ShoulderRig.Bound(config.ImmersiveStrongShoulderStrength,
            ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent, ImmersiveMotionDefaults.DefaultStrengthPercent);
        var (tpSlotKey, shSlotKey) = StyleStrengthKeys(config.ImmersiveStyle);
        var (slotTp, slotSh) = config.GetImmersiveStyleStrengths(config.ImmersiveStyle);
        if (settings[tpSlotKey] != null) config.ImmersiveThirdPersonStrength = slotTp;
        else slotTp = config.ImmersiveThirdPersonStrength;
        if (settings[shSlotKey] != null) config.ImmersiveShoulderStrength = slotSh;
        else slotSh = config.ImmersiveShoulderStrength;
        config.SetImmersiveStyleStrengths(config.ImmersiveStyle, slotTp, slotSh);
        config.ImmersiveSoftnessMs = ShoulderRig.Bound(config.ImmersiveSoftnessMs,
            ImmersiveMotionDefaults.MinSoftnessMs, ImmersiveMotionDefaults.MaxSoftnessMs, ImmersiveMotionDefaults.DefaultSoftnessMs);
        config.ShoulderFlightHorizontalPercent = Math.Clamp(config.ShoulderFlightHorizontalPercent, 0, ShoulderFlightFraming.MaxPercent);
        config.ShoulderFlightVerticalPercent = Math.Clamp(config.ShoulderFlightVerticalPercent, 0, ShoulderFlightFraming.MaxPercent);
        config.ShoulderFlightFramingSeconds = Math.Clamp(config.ShoulderFlightFramingSeconds, ShoulderFlightFraming.MinSeconds, ShoulderFlightFraming.MaxSeconds);
        config.ShoulderFlightLevelPercent = Math.Clamp(config.ShoulderFlightLevelPercent, ShoulderFlightFraming.MinLevel, ShoulderFlightFraming.MaxLevel);
        config.ShoulderFlightAimPercent = Math.Clamp(config.ShoulderFlightAimPercent, 0, 100);
        config.ShoulderFlightPullback = Math.Clamp(config.ShoulderFlightPullback, 0, ShoulderFlightFraming.MaxPullback);
        config.Settings_YawSmoothing = Math.Clamp(config.Settings_YawSmoothing, 0, 100);
        config.Settings_PitchSmoothing = Math.Clamp(config.Settings_PitchSmoothing, 0, 100);
        config.Settings_RollSmoothing = Math.Clamp(config.Settings_RollSmoothing, 0, 100);
        return Capture(config);
    }

    private static (string ThirdPersonKey, string ShoulderKey) StyleStrengthKeys(ImmersiveMotionStyle style) =>
        Configuration.NormalizeImmersiveStyle(style) switch
        {
            ImmersiveMotionStyle.Gentle => (nameof(Configuration.ImmersiveGentleThirdPersonStrength), nameof(Configuration.ImmersiveGentleShoulderStrength)),
            ImmersiveMotionStyle.Strong => (nameof(Configuration.ImmersiveStrongThirdPersonStrength), nameof(Configuration.ImmersiveStrongShoulderStrength)),
            _ => (nameof(Configuration.ImmersiveNaturalThirdPersonStrength), nameof(Configuration.ImmersiveNaturalShoulderStrength)),
        };

    private static bool MatchesShape(JObject settings, JObject defaults)
    {
        foreach (var property in settings.Properties())
        {
            var value = property.Value;
            var valid = defaults[property.Name] switch
            {
                JObject section => value is JObject child && MatchesShape(child, section),
                { Type: JTokenType.Boolean } => value.Type == JTokenType.Boolean,
                { Type: JTokenType.Integer or JTokenType.Float } =>
                    value.Type is JTokenType.Integer or JTokenType.Float && float.IsFinite(value.Value<float>()),
                _ => false
            };
            if (!valid) return false;
        }
        return true;
    }

    internal static bool ValidName(string name) =>
        name.Length is > 0 and <= MaxNameLength && !name.Any(char.IsControl);

    internal static bool HasName(IEnumerable<CameraPreset> list, string name) =>
        list.Any(preset => string.Equals(preset.Name, name, StringComparison.OrdinalIgnoreCase));

    internal static string UniqueName(IEnumerable<CameraPreset> list, string name)
    {
        if (!HasName(list, name)) return name;
        for (var index = 2; ; index++)
        {
            var suffix = $" ({index})";
            var length = Math.Min(name.Length, MaxNameLength - suffix.Length);
            if (char.IsHighSurrogate(name[length - 1])) length--;
            var candidate = name[..length] + suffix;
            if (!HasName(list, candidate)) return candidate;
        }
    }

    internal static List<CameraPreset> Read(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxFileBytes) throw new InvalidDataException("Preset file is too large.");
        using var text = new StreamReader(stream);
        using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None, MaxDepth = 12 };
        var document = JObject.Load(reader, LoadSettings);
        if (reader.Read() || document["Format"]?.Type != JTokenType.String || (string?)document["Format"] != Format ||
            document["Version"]?.Type != JTokenType.Integer || (long?)document["Version"] != Version ||
            document["Presets"] is not JArray presets || presets.Count is 0 or > MaxCount)
            throw new InvalidDataException("Unsupported preset file.");

        var result = new List<CameraPreset>();
        foreach (var item in presets)
        {
            if (item is not JObject entry || entry["Name"]?.Type != JTokenType.String ||
                entry["Settings"] is not JObject settings)
                throw new InvalidDataException("Invalid preset entry.");
            var name = ((string)entry["Name"]!).Trim();
            if (!ValidName(name)) throw new InvalidDataException("Invalid preset name.");
            result.Add(new CameraPreset { Name = name, Settings = Normalize(settings) });
        }
        return result;
    }

    internal static void Write(string path, IReadOnlyCollection<CameraPreset> presets)
    {
        if (presets.Count is 0 or > MaxCount) throw new InvalidDataException("Invalid number of presets.");
        var entries = new JArray(presets.Select(preset => new JObject
        {
            ["Name"] = preset.Name,
            ["Settings"] = Normalize(preset.Settings)
        }));
        var document = new JObject { ["Format"] = Format, ["Version"] = Version, ["Presets"] = entries };
        var temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $".povplus-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            using (var text = new StreamWriter(stream))
            using (var writer = new JsonTextWriter(text) { Formatting = Formatting.Indented })
                document.WriteTo(writer);
            File.Move(temporary, path);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
