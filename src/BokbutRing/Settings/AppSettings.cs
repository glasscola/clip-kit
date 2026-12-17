using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace BokbutRing.Settings
{
    public static class Limits
    {
        public const int SetCount = 4;
        public const int SlotCount = 4;
        public const int HoldMin = 200, HoldMax = 800, HoldDefault = 300;
        public const int DiameterMin = 160, DiameterMax = 280, DiameterDefault = 200;
        public const int RestoreMin = 100, RestoreMax = 1000, RestoreDefault = 500;
        public const int MaxSlotChars = 20000;
    }

    [DataContract]
    public sealed class Slot
    {
        [DataMember(Name = "text", Order = 1)] public string Text { get; set; } = "";
    }

    [DataContract]
    public sealed class SlotSet
    {
        [DataMember(Name = "slots", Order = 1)] public List<Slot> Slots { get; set; } = new List<Slot>();
    }

    [DataContract]
    public sealed class HotkeyData
    {
        [DataMember(Name = "vk", Order = 1)] public int Vk { get; set; }
        [DataMember(Name = "ctrl", Order = 2)] public bool Ctrl { get; set; }
        [DataMember(Name = "shift", Order = 3)] public bool Shift { get; set; }
        [DataMember(Name = "alt", Order = 4)] public bool Alt { get; set; }
        [DataMember(Name = "win", Order = 5)] public bool Win { get; set; }
    }

    [DataContract]
    public sealed class TriggerOptions
    {
        /// <summary>holdCtrlV | hotkey</summary>
        [DataMember(Name = "mode", Order = 1)] public string Mode { get; set; } = "holdCtrlV";
        [DataMember(Name = "holdMs", Order = 2)] public int HoldMs { get; set; } = Limits.HoldDefault;
        [DataMember(Name = "hotkey", Order = 3)] public HotkeyData Hotkey { get; set; }
    }

    [DataContract]
    public sealed class Options
    {
        [DataMember(Name = "startWithWindows", Order = 1)] public bool StartWithWindows { get; set; }
        [DataMember(Name = "restoreDelayMs", Order = 2)] public int RestoreDelayMs { get; set; } = Limits.RestoreDefault;
        [DataMember(Name = "trigger", Order = 3)] public TriggerOptions Trigger { get; set; } = new TriggerOptions();
        [DataMember(Name = "menuDiameter", Order = 4)] public int MenuDiameter { get; set; } = Limits.DiameterDefault;
        /// <summary>off | fast | normal | slow</summary>
        [DataMember(Name = "motionSpeed", Order = 5)] public string MotionSpeed { get; set; } = "normal";
        /// <summary>fadeScale | fade</summary>
        [DataMember(Name = "openEffect", Order = 6)] public string OpenEffect { get; set; } = "fadeScale";
        /// <summary>caret | mouse</summary>
        [DataMember(Name = "menuAnchor", Order = 7)] public string MenuAnchor { get; set; } = "caret";
        /// <summary>center | below</summary>
        [DataMember(Name = "menuPlacement", Order = 8)] public string MenuPlacement { get; set; } = "center";
        [DataMember(Name = "excludedProcesses", Order = 9)] public List<string> ExcludedProcesses { get; set; } = DefaultExcluded();
        /// <summary>light(기본) | dark | system</summary>
        [DataMember(Name = "themeMode", Order = 10)] public string ThemeMode { get; set; } = "light";
        // Ctrl+C 길게 눌러 저장 메뉴. 예전 설정 파일에는 없으므로 비어 있으면 켜짐으로 본다.
        [DataMember(Name = "copyHoldSave", Order = 11, EmitDefaultValue = false)] private bool? _copyHoldSave;
        public bool CopySave { get => _copyHoldSave != false; set => _copyHoldSave = value; }

        public static List<string> DefaultExcluded() => new List<string> { "mstsc.exe", "vmconnect.exe" };

        public double MotionFactor
        {
            get
            {
                switch (MotionSpeed)
                {
                    case "off": return 0;
                    case "fast": return 0.6;
                    case "slow": return 1.6;
                    default: return 1.0;
                }
            }
        }
    }

    [DataContract]
    public sealed class AppSettings
    {
        public const int CurrentSchema = 1;

        [DataMember(Name = "schemaVersion", Order = 1)] public int SchemaVersion { get; set; } = CurrentSchema;
        [DataMember(Name = "activeSet", Order = 2)] public int ActiveSet { get; set; }
        [DataMember(Name = "sets", Order = 3)] public List<SlotSet> Sets { get; set; } = new List<SlotSet>();
        [DataMember(Name = "options", Order = 4)] public Options Options { get; set; } = new Options();

        public static AppSettings CreateDefault()
        {
            var s = new AppSettings();
            s.Normalize();
            return s;
        }

        public Slot GetSlot(int set, int slot) => Sets[set].Slots[slot];

        /// <summary>불러온 값의 빈 곳·범위 밖 값을 기본값으로 바로잡는다. 바뀐 것이 있으면 true.</summary>
        public bool Normalize()
        {
            bool changed = false;
            if (Sets == null) { Sets = new List<SlotSet>(); changed = true; }
            while (Sets.Count < Limits.SetCount) { Sets.Add(new SlotSet()); changed = true; }
            if (Sets.Count > Limits.SetCount) { Sets = Sets.Take(Limits.SetCount).ToList(); changed = true; }
            for (int i = 0; i < Sets.Count; i++)
            {
                if (Sets[i] == null) { Sets[i] = new SlotSet(); changed = true; }
                if (Sets[i].Slots == null) { Sets[i].Slots = new List<Slot>(); changed = true; }
                var slots = Sets[i].Slots;
                while (slots.Count < Limits.SlotCount) { slots.Add(new Slot()); changed = true; }
                if (slots.Count > Limits.SlotCount) { Sets[i].Slots = slots.Take(Limits.SlotCount).ToList(); changed = true; }
                for (int k = 0; k < Sets[i].Slots.Count; k++)
                {
                    if (Sets[i].Slots[k] == null) { Sets[i].Slots[k] = new Slot(); changed = true; }
                    var sl = Sets[i].Slots[k];
                    if (sl.Text == null) { sl.Text = ""; changed = true; }
                    if (sl.Text.Length > Limits.MaxSlotChars) { sl.Text = sl.Text.Substring(0, Limits.MaxSlotChars); changed = true; }
                }
            }
            if (ActiveSet < 0 || ActiveSet >= Limits.SetCount) { ActiveSet = 0; changed = true; }
            if (Options == null) { Options = new Options(); changed = true; }
            var o = Options;
            if (o.Trigger == null) { o.Trigger = new TriggerOptions(); changed = true; }
            if (o.Trigger.Mode != "holdCtrlV" && o.Trigger.Mode != "hotkey") { o.Trigger.Mode = "holdCtrlV"; changed = true; }
            if (o.Trigger.Mode == "hotkey" && (o.Trigger.Hotkey == null || o.Trigger.Hotkey.Vk <= 0)) { o.Trigger.Mode = "holdCtrlV"; changed = true; }
            changed |= Clamp(o.Trigger.HoldMs, Limits.HoldMin, Limits.HoldMax, Limits.HoldDefault, v => o.Trigger.HoldMs = v);
            changed |= Clamp(o.MenuDiameter, Limits.DiameterMin, Limits.DiameterMax, Limits.DiameterDefault, v => o.MenuDiameter = v);
            changed |= Clamp(o.RestoreDelayMs, Limits.RestoreMin, Limits.RestoreMax, Limits.RestoreDefault, v => o.RestoreDelayMs = v);
            changed |= OneOf(o.MotionSpeed, new[] { "off", "fast", "normal", "slow" }, "normal", v => o.MotionSpeed = v);
            changed |= OneOf(o.OpenEffect, new[] { "fadeScale", "fade" }, "fadeScale", v => o.OpenEffect = v);
            changed |= OneOf(o.MenuAnchor, new[] { "caret", "mouse" }, "caret", v => o.MenuAnchor = v);
            changed |= OneOf(o.MenuPlacement, new[] { "center", "below" }, "center", v => o.MenuPlacement = v);
            changed |= OneOf(o.ThemeMode, new[] { "light", "dark", "system" }, "light", v => o.ThemeMode = v);
            if (o.ExcludedProcesses == null) { o.ExcludedProcesses = Options.DefaultExcluded(); changed = true; }
            var cleaned = o.ExcludedProcesses.Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim().ToLowerInvariant()).Distinct().ToList();
            if (cleaned.Count != o.ExcludedProcesses.Count || !cleaned.SequenceEqual(o.ExcludedProcesses)) { o.ExcludedProcesses = cleaned; changed = true; }
            if (SchemaVersion != CurrentSchema) { SchemaVersion = CurrentSchema; changed = true; }
            return changed;
        }

        private static bool Clamp(int value, int min, int max, int def, Action<int> set)
        {
            if (value < min || value > max) { set(def); return true; }
            return false;
        }

        private static bool OneOf(string value, string[] allowed, string def, Action<string> set)
        {
            if (Array.IndexOf(allowed, value) < 0) { set(def); return true; }
            return false;
        }
    }
}
