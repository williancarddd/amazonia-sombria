using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Presentation.Vfx;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Client.UI.Screens;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

/// <summary>
/// Live visual preview state requested by the Totem dos Cinco Caminhos modal, consumed by
/// <see cref="GameplayScene"/> to drive the animated pre-rendered 3D paper-doll showcase.
/// </summary>
public readonly record struct TotemPreviewRequest(
    string BodyVariant,
    string? WeaponItemId,
    string? OutfitItemId,
    string? TalismanItemId,
    float YawRadians,
    bool IsRunning,
    int ActionTriggerVersion,
    bool ActionIsCast,
    string? ActionCombatRange);

public sealed partial class RpgHudOverlay
{
    private const int TotemStageFeetInset = 54;
    private const float TotemPreviewScale = 2.15f;
    private const int TotemMoteCount = 24;

    private int _totemTab; // 0 = Os 5 Caminhos, 1 = Como Funciona o Jogo
    private bool _totemGuideVisited;
    private string? _totemLastClassId;
    private string? _totemPreviewWeaponId;
    private int _totemPreviewOutfitIndex = -1;  // -1 = none (shows body paint clearly)
    private int _totemPreviewTalismanIndex = -1;
    private float _totemPreviewYaw = 0.42f; // Slight 3/4 heroic angle toward camera
    private bool _totemPreviewDragging;
    private int _totemPreviewDragStartX;
    private float _totemPreviewDragStartYaw;
    private bool _totemPreviewRunning;
    private int _totemSelectedSkillIdx;
    private int _totemActionVersion;
    private bool _totemActionIsCast;
    private string? _totemActionCombatRange;

    // Smooth visual animations on the Totem modal
    private float _totemAnimTime;
    private float _totemVfxElapsed = 10f;
    private float _totemVfxDuration = 0.75f;
    private TotemVfxStyle _totemVfxStyle = TotemVfxStyles.ForWeapon(null);
    private ElementVfxPalette? _vfxPalette;

    /// <summary>The game's element palette (same styles as the world VFX, V24), built once per session data.</summary>
    private ElementVfxPalette VfxPaletteFor(RpgSessionController rpg) => _vfxPalette ??= new ElementVfxPalette(rpg.Data);
    private bool _totemVfxIsSkill;
    private string _totemDemoCaption = string.Empty;
    private float _totemDispHealth = 100f;
    private float _totemDispSap = 70f;
    private float _totemDispStr = 6f;
    private float _totemDispDex = 6f;
    private float _totemDispVit = 6f;
    private float _totemDispSpi = 6f;
    private bool _totemStatsInitialized;

    private readonly record struct TotemTooltipPayload(string Title, string Body, Color Accent);

    /// <summary>
    /// Everything the Totem lists, collected once per content set: its drawing, hover, click and preview paths all
    /// run every frame while it is open, so none of them may sort or filter the data again (no per-frame lists).
    /// </summary>
    private sealed class TotemContent
    {
        public required GameDataSet Source { get; init; }
        public required ClassDefinition[] Classes { get; init; }
        public required ItemDefinition[] Outfits { get; init; }
        public required ItemDefinition[] Talismans { get; init; }
        public required Dictionary<string, ItemDefinition[]> Weapons { get; init; }
        public required Dictionary<string, (SkillTreeNodeDefinition Node, SkillDefinition Skill)[]> SignatureSkills { get; init; }

        /// <summary>Formatted labels per class id, filled on first draw of that class.</summary>
        public Dictionary<string, TotemClassTexts> Texts { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>The Totem's formatted labels for one path (they depend on the data only, not on the frame).</summary>
    private sealed class TotemClassTexts
    {
        public required string PowerLabel { get; init; }
        public required string LoreQuote { get; init; }
        public required string RangeTag { get; init; }
        public required string RangeTagAwakened { get; init; }
        public required string[] WeaponTags { get; init; }
        public required string[] SkillMeta { get; init; }
    }

    private TotemContent? _totemContent;

    private TotemContent TotemData(RpgSessionController rpg)
    {
        if (_totemContent is { } cached && ReferenceEquals(cached.Source, rpg.Data))
            return cached;

        var data = rpg.Data;
        var classes = data.Classes.Values.Where(c => c.IsEnabled).ToArray();
        _totemContent = new TotemContent
        {
            Source = data,
            Classes = classes,
            Outfits = CollectUniversalSlotItems(data, "outfit"),
            Talismans = CollectUniversalSlotItems(data, "talisman"),
            Weapons = classes.ToDictionary(c => c.Id, c => CollectClassWeapons(data, c), StringComparer.Ordinal),
            SignatureSkills = classes.ToDictionary(c => c.Id, c => CollectClassSignatureSkills(data, c), StringComparer.Ordinal),
        };
        return _totemContent;
    }

    private ClassDefinition[] GetEnabledClasses(RpgSessionController rpg) => TotemData(rpg).Classes;

    private ItemDefinition[] GetClassWeapons(RpgSessionController rpg, ClassDefinition cls) =>
        TotemData(rpg).Weapons.TryGetValue(cls.Id, out var weapons) ? weapons : [];

    private ItemDefinition[] GetUniversalSlotItems(RpgSessionController rpg, string slot) =>
        string.Equals(slot, "outfit", StringComparison.Ordinal) ? TotemData(rpg).Outfits : TotemData(rpg).Talismans;

    private (SkillTreeNodeDefinition Node, SkillDefinition Skill)[] GetClassSignatureSkills(RpgSessionController rpg, ClassDefinition cls) =>
        TotemData(rpg).SignatureSkills.TryGetValue(cls.Id, out var skills) ? skills : [];

    /// <summary>The path's formatted labels, built the first time the path is drawn.</summary>
    private TotemClassTexts TotemTexts(RpgSessionController rpg, ClassDefinition cls)
    {
        var content = TotemData(rpg);
        if (content.Texts.TryGetValue(cls.Id, out var texts))
            return texts;

        string separator = _text.Get("ui.format.list_separator");
        ItemDefinition? startWeapon = cls.StartingWeaponId is not null && rpg.Data.Items.TryGetValue(cls.StartingWeaponId, out var sw) ? sw : null;
        string rangeTag = CombatRangeLabel(startWeapon?.CombatRange);
        var weapons = GetClassWeapons(rpg, cls);
        var weaponTags = new string[weapons.Length];
        for (int i = 0; i < weapons.Length; i++)
        {
            var wep = weapons[i];
            string tag = string.Equals(wep.Id, cls.StartingWeaponId, StringComparison.Ordinal)
                ? _text.Get("ui.totem.weapon_starting")
                : wep.RequiredClassId is null
                    ? _text.Get("ui.totem.weapon_relic")
                    : _text.Get("ui.totem.weapon_path");
            weaponTags[i] = string.Concat(tag, separator, CombatRangeLabel(wep.CombatRange));
        }

        var skills = GetClassSignatureSkills(rpg, cls);
        var skillMeta = new string[skills.Length];
        for (int i = 0; i < skills.Length; i++)
        {
            skillMeta[i] = _numbers.Template("ui.totem.skill_meta_short",
                UiNumberFormat.Integer(skills[i].Node.RequiredLevel), UiNumberFormat.Whole(skills[i].Skill.SapCost));
        }

        texts = new TotemClassTexts
        {
            PowerLabel = _numbers.Template("ui.stat.label_value", _text.Get("ui.totem.power_label"), GetPrimaryPowerAttributeLabel(cls)),
            LoreQuote = _numbers.Template("ui.bag.lore_quote", cls.FantasySummary),
            RangeTag = rangeTag,
            RangeTagAwakened = string.Concat(rangeTag, separator, _text.Get("ui.totem.current_badge")),
            WeaponTags = weaponTags,
            SkillMeta = skillMeta,
        };
        content.Texts[cls.Id] = texts;
        return texts;
    }

    private string CombatRangeLabel(string? combatRange) =>
        string.Equals(combatRange, "ranged", StringComparison.OrdinalIgnoreCase)
            ? _text.Get("ui.bag.combat_range.ranged")
            : _text.Get("ui.bag.combat_range.melee");

    private static ItemDefinition[] CollectClassWeapons(GameDataSet data, ClassDefinition cls)
    {
        var list = new List<ItemDefinition>();
        foreach (var item in data.Items.Values)
        {
            if (!string.Equals(item.ItemType, "equipment", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(item.EquipmentSlot, "weapon", StringComparison.OrdinalIgnoreCase))
                continue;
            if (item.RequiredClassId is null || string.Equals(item.RequiredClassId, cls.Id, StringComparison.Ordinal))
                list.Add(item);
        }

        list.Sort((a, b) =>
        {
            bool aStart = string.Equals(a.Id, cls.StartingWeaponId, StringComparison.Ordinal);
            bool bStart = string.Equals(b.Id, cls.StartingWeaponId, StringComparison.Ordinal);
            if (aStart != bStart) return aStart ? -1 : 1;

            bool aClass = string.Equals(a.RequiredClassId, cls.Id, StringComparison.Ordinal);
            bool bClass = string.Equals(b.RequiredClassId, cls.Id, StringComparison.Ordinal);
            if (aClass != bClass) return aClass ? -1 : 1;

            int priceCmp = a.BuyPriceAmber.CompareTo(b.BuyPriceAmber);
            return priceCmp != 0 ? priceCmp : string.Compare(a.Id, b.Id, StringComparison.Ordinal);
        });
        return list.ToArray();
    }

    private static ItemDefinition[] CollectUniversalSlotItems(GameDataSet data, string slot)
    {
        var list = new List<ItemDefinition>();
        foreach (var item in data.Items.Values)
        {
            if (string.Equals(item.ItemType, "equipment", StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.EquipmentSlot, slot, StringComparison.OrdinalIgnoreCase))
            {
                list.Add(item);
            }
        }
        list.Sort((a, b) =>
        {
            int priceCmp = a.BuyPriceAmber.CompareTo(b.BuyPriceAmber);
            return priceCmp != 0 ? priceCmp : string.Compare(a.Id, b.Id, StringComparison.Ordinal);
        });
        return list.ToArray();
    }

    private static (SkillTreeNodeDefinition Node, SkillDefinition Skill)[] CollectClassSignatureSkills(GameDataSet data, ClassDefinition cls)
    {
        var list = new List<(SkillTreeNodeDefinition, SkillDefinition)>();
        var nodes = data.SkillTreeNodes.Values
            .Where(n => string.Equals(n.ClassId, cls.Id, StringComparison.Ordinal))
            .OrderBy(n => n.RequiredLevel)
            .ThenBy(n => n.BranchSide, StringComparer.Ordinal);

        foreach (var node in nodes)
        {
            if (data.Skills.TryGetValue(node.SkillId, out var sk))
                list.Add((node, sk));
            if (list.Count >= 3)
                break;
        }
        return list.ToArray();
    }

    /// <summary>Resets transient preview state when leaving the Totem modal.</summary>
    private void ResetTotemModalTransientState()
    {
        _totemPreviewDragging = false;
        _totemTab = 0;
        _totemLastClassId = null;
        _totemStatsInitialized = false;
    }

    /// <summary>Advances continuous stage animations and smooth stat bars while the Totem modal is open.</summary>
    public void UpdateTotemAnimation(float realDeltaSeconds, RpgSessionController rpg)
    {
        if (rpg.ActiveModal != RpgModalKind.ClassSelection)
            return;

        float dt = Math.Clamp(realDeltaSeconds, 0f, 0.1f);
        _totemAnimTime += dt;
        if (_totemVfxElapsed < _totemVfxDuration + 0.5f)
            _totemVfxElapsed += dt;

        var classes = GetEnabledClasses(rpg);
        if (classes.Length == 0)
            return;

        int selIdx = Math.Clamp(rpg.ModalSelectionIndex, 0, classes.Length - 1);
        var cls = classes[selIdx];
        SyncSelectedClassForTotem(rpg, cls, triggerDemo: true);

        float lerp = _totemStatsInitialized ? Math.Clamp(dt * 11f, 0f, 1f) : 1f;
        _totemDispHealth = MathHelper.Lerp(_totemDispHealth, cls.BaseHealth, lerp);
        _totemDispSap = MathHelper.Lerp(_totemDispSap, cls.BaseSap, lerp);
        _totemDispStr = MathHelper.Lerp(_totemDispStr, cls.BaseStrength, lerp);
        _totemDispDex = MathHelper.Lerp(_totemDispDex, cls.BaseDexterity, lerp);
        _totemDispVit = MathHelper.Lerp(_totemDispVit, cls.BaseVitality, lerp);
        _totemDispSpi = MathHelper.Lerp(_totemDispSpi, cls.BaseSpirit, lerp);
        _totemStatsInitialized = true;
    }

    /// <summary>Returns the current paper-doll preview layers, facing and demo action for GameplayScene.</summary>
    public TotemPreviewRequest GetTotemPreviewRequest(RpgSessionController rpg)
    {
        var classes = GetEnabledClasses(rpg);
        if (classes.Length == 0)
            return new TotemPreviewRequest("neutral", null, null, null, _totemPreviewYaw, false, _totemActionVersion, false, null);

        int selIdx = Math.Clamp(rpg.ModalSelectionIndex, 0, classes.Length - 1);
        var cls = classes[selIdx];
        SyncSelectedClassForTotem(rpg, cls, triggerDemo: false);

        var outfits = GetUniversalSlotItems(rpg, "outfit");
        var talismans = GetUniversalSlotItems(rpg, "talisman");
        string? outfitId = _totemPreviewOutfitIndex >= 0 && _totemPreviewOutfitIndex < outfits.Length
            ? outfits[_totemPreviewOutfitIndex].Id
            : null;
        string? talismanId = _totemPreviewTalismanIndex >= 0 && _totemPreviewTalismanIndex < talismans.Length
            ? talismans[_totemPreviewTalismanIndex].Id
            : null;

        string variant = string.IsNullOrWhiteSpace(cls.PaletteVariant) ? "neutral" : cls.PaletteVariant;
        return new TotemPreviewRequest(
            variant,
            _totemPreviewWeaponId,
            outfitId,
            talismanId,
            _totemPreviewYaw,
            _totemPreviewRunning,
            _totemActionVersion,
            _totemActionIsCast,
            _totemActionCombatRange);
    }

    private void SyncSelectedClassForTotem(RpgSessionController rpg, ClassDefinition cls, bool triggerDemo)
    {
        if (string.Equals(_totemLastClassId, cls.Id, StringComparison.Ordinal))
            return;

        _totemLastClassId = cls.Id;
        _totemSelectedSkillIdx = 0;

        var weapons = GetClassWeapons(rpg, cls);
        _totemPreviewWeaponId = cls.StartingWeaponId is not null && rpg.Data.Items.ContainsKey(cls.StartingWeaponId)
            ? cls.StartingWeaponId
            : weapons.Length > 0 ? weapons[0].Id : null;

        if (triggerDemo)
            TriggerTotemWeaponDemo(rpg, playAudio: false);
    }

    private void TriggerTotemWeaponDemo(RpgSessionController rpg, bool playAudio)
    {
        ItemDefinition? weapon = _totemPreviewWeaponId is not null && rpg.Data.Items.TryGetValue(_totemPreviewWeaponId, out var w)
            ? w
            : null;

        _totemActionVersion++;
        _totemActionIsCast = false;
        _totemActionCombatRange = weapon?.CombatRange;
        _totemVfxElapsed = 0f;
        _totemVfxDuration = 0.68f;
        _totemVfxIsSkill = false;
        _totemVfxStyle = TotemVfxStyles.ForWeapon(weapon is not null ? rpg.ItemEffects.Get(weapon.Id).VfxProfile : null);
        _totemDemoCaption = weapon is not null
            ? _numbers.Template("ui.totem.demo_caption", weapon.DisplayName, _text.Get("ui.totem.demo_attack_tag"))
            : _text.Get("ui.totem.demo_attack_tag");

        if (playAudio)
            _events.Publish(new UiFeedback(UiSound.Select));
    }

    private void TriggerTotemSkillDemo(RpgSessionController rpg, ClassDefinition cls, int skillIndex, bool playAudio)
    {
        var skills = GetClassSignatureSkills(rpg, cls);
        if (skills.Length == 0)
            return;

        int idx = Math.Clamp(skillIndex, 0, skills.Length - 1);
        _totemSelectedSkillIdx = idx;
        var sk = skills[idx].Skill;

        _totemActionVersion++;
        _totemActionIsCast = true;
        _totemActionCombatRange = null;
        _totemVfxElapsed = 0f;
        _totemVfxDuration = 0.92f;
        _totemVfxIsSkill = true;
        var effect = rpg.SkillEffects.Get(sk.Id);
        _totemVfxStyle = TotemVfxStyles.ForSkill(VfxPaletteFor(rpg), effect.Behavior, sk.ElementId, effect.ZoneTag);
        _totemDemoCaption = _numbers.Template("ui.totem.demo_caption", sk.DisplayName, _text.Get("ui.totem.demo_skill_tag"));

        if (playAudio)
            _events.Publish(new UiFeedback(UiSound.Confirm));
    }

    private bool HandleClassSelectionInput(RpgSessionController rpg, in InputFrame input, TotemScreenLayout totem, Point mouse, bool clicked)
    {
        var classes = GetEnabledClasses(rpg);
        if (classes.Length == 0)
            return true;

        int selIdx = Math.Clamp(rpg.ModalSelectionIndex, 0, classes.Length - 1);
        rpg.ModalSelectionIndex = selIdx;
        var cls = classes[selIdx];
        SyncSelectedClassForTotem(rpg, cls, triggerDemo: true);

        // Stage drag rotation (keeps smooth control while dragging)
        if (_totemPreviewDragging)
        {
            if (!input.IsHeld(GameAction.UiClick))
            {
                _totemPreviewDragging = false;
                return true;
            }
            _totemPreviewYaw = MathHelper.WrapAngle(_totemPreviewDragStartYaw + (mouse.X - _totemPreviewDragStartX) * (MathHelper.TwoPi / totem.Stage.Width));
            return true;
        }

        // Top tabs ("Os 5 Caminhos" / "Como Funciona o Jogo")
        if (clicked)
        {
            if (totem.Tab(0).Contains(mouse))
            {
                if (_totemTab != 0)
                {
                    _totemTab = 0;
                    _events.Publish(new UiFeedback(UiSound.Click));
                }
                return true;
            }
            if (totem.Tab(1).Contains(mouse))
            {
                if (_totemTab != 1)
                {
                    _totemTab = 1;
                    _totemGuideVisited = true;
                    _events.Publish(new UiFeedback(UiSound.Click));
                }
                return true;
            }
        }

        if (input.IsPressed(GameAction.ToggleMap)) // The map key toggles between the Paths and Guide tabs
        {
            _totemTab = _totemTab == 0 ? 1 : 0;
            if (_totemTab == 1) _totemGuideVisited = true;
            _events.Publish(new UiFeedback(UiSound.Click));
            return true;
        }

        // Guide tab ("Como Funciona o Jogo")
        if (_totemTab == 1)
        {
            if ((clicked && totem.FooterAction.Contains(mouse))
                || input.IsPressed(GameAction.Confirm)
                || input.IsPressed(GameAction.NavigateLeft))
            {
                _totemTab = 0;
                _events.Publish(new UiFeedback(UiSound.Click));
            }
            return true;
        }

        // Keyboard turntable rotation
        if (input.IsPressed(GameAction.RotatePreviewLeft))
        {
            StepTotemPreviewYaw(-1);
            return true;
        }
        if (input.IsPressed(GameAction.RotatePreviewRight))
        {
            StepTotemPreviewYaw(+1);
            return true;
        }

        // Keyboard path browsing: the fixed UI keys (W/S and the arrows, V26), never the rebindable movement.
        if (input.IsPressed(GameAction.NavigateUp))
        {
            rpg.ModalSelectionIndex = (selIdx - 1 + classes.Length) % classes.Length;
            SyncSelectedClassForTotem(rpg, classes[rpg.ModalSelectionIndex], triggerDemo: true);
            _events.Publish(new UiFeedback(UiSound.Click));
            return true;
        }
        if (input.IsPressed(GameAction.NavigateDown))
        {
            rpg.ModalSelectionIndex = (selIdx + 1) % classes.Length;
            SyncSelectedClassForTotem(rpg, classes[rpg.ModalSelectionIndex], triggerDemo: true);
            _events.Publish(new UiFeedback(UiSound.Click));
            return true;
        }

        // Enter (never Space, V52) awakens the path, or opens the Raízes when one is already awakened (non-dev).
        if (input.IsPressed(GameAction.Confirm))
        {
            ExecuteTotemPrimaryAction(rpg, cls);
            return true;
        }

        if (!clicked)
            return true;

        // 1. "Guia Completo" button inside top mechanics banner
        if (totem.BannerGuideButton.Contains(mouse))
        {
            _totemTab = 1;
            _totemGuideVisited = true;
            _events.Publish(new UiFeedback(UiSound.Click));
            return true;
        }

        // 2. Left column: select any of the 5 paths (never locks permanently on click!)
        for (int i = 0; i < classes.Length; i++)
        {
            if (totem.ClassCard(i).Contains(mouse))
            {
                bool changed = rpg.ModalSelectionIndex != i;
                rpg.ModalSelectionIndex = i;
                if (changed)
                    SyncSelectedClassForTotem(rpg, classes[i], triggerDemo: true);
                else
                    TriggerTotemWeaponDemo(rpg, playAudio: false);
                _events.Publish(new UiFeedback(UiSound.Click));
                return true;
            }
        }

        // 3. Center stage rotation arrows & drag
        if (totem.StageArrow(-1).Contains(mouse))
        {
            StepTotemPreviewYaw(-1);
            return true;
        }
        if (totem.StageArrow(+1).Contains(mouse))
        {
            StepTotemPreviewYaw(+1);
            return true;
        }
        if (totem.Stage.Contains(mouse))
        {
            _totemPreviewDragging = true;
            _totemPreviewDragStartX = mouse.X;
            _totemPreviewDragStartYaw = _totemPreviewYaw;
            return true;
        }

        // 4. Interactive demo buttons below the stage
        if (totem.DemoButton(0, 0).Contains(mouse))
        {
            TriggerTotemWeaponDemo(rpg, playAudio: true);
            return true;
        }
        if (totem.DemoButton(0, 1).Contains(mouse))
        {
            var skills = GetClassSignatureSkills(rpg, cls);
            int nextSkill = skills.Length > 0 ? (_totemSelectedSkillIdx + 1) % skills.Length : 0;
            TriggerTotemSkillDemo(rpg, cls, nextSkill, playAudio: true);
            return true;
        }
        if (totem.DemoButton(1, 0).Contains(mouse))
        {
            _totemPreviewRunning = !_totemPreviewRunning;
            _events.Publish(new UiFeedback(UiSound.Click));
            return true;
        }
        if (totem.DemoButton(1, 1).Contains(mouse))
        {
            CycleTotemOutfitAndTalisman(rpg);
            _events.Publish(new UiFeedback(UiSound.Click));
            return true;
        }

        // 5. Right column: clickable weapon chips & Veste / Talismã try-on chips
        var weapons = GetClassWeapons(rpg, cls);
        for (int i = 0; i < weapons.Length; i++)
        {
            if (totem.WeaponChip(i, weapons.Length).Contains(mouse))
            {
                _totemPreviewWeaponId = weapons[i].Id;
                TriggerTotemWeaponDemo(rpg, playAudio: true);
                return true;
            }
        }
        if (totem.OtherSlotChip(0).Contains(mouse))
        {
            var outfits = GetUniversalSlotItems(rpg, "outfit");
            _totemPreviewOutfitIndex = outfits.Length == 0 ? -1 : (_totemPreviewOutfitIndex + 2) % (outfits.Length + 1) - 1;
            _events.Publish(new UiFeedback(UiSound.Click));
            return true;
        }
        if (totem.OtherSlotChip(1).Contains(mouse))
        {
            var talismans = GetUniversalSlotItems(rpg, "talisman");
            _totemPreviewTalismanIndex = talismans.Length == 0 ? -1 : (_totemPreviewTalismanIndex + 2) % (talismans.Length + 1) - 1;
            _events.Publish(new UiFeedback(UiSound.Click));
            return true;
        }

        // 6. Right column: clickable signature skill cards
        var sigSkills = GetClassSignatureSkills(rpg, cls);
        for (int i = 0; i < sigSkills.Length; i++)
        {
            if (totem.SkillChip(i, sigSkills.Length).Contains(mouse))
            {
                TriggerTotemSkillDemo(rpg, cls, i, playAudio: true);
                return true;
            }
        }

        // 7. Footer primary CTA button ("Despertar Caminho" / "Abrir Raízes do Caminho")
        if (totem.FooterAction.Contains(mouse))
        {
            ExecuteTotemPrimaryAction(rpg, cls);
            return true;
        }

        return true;
    }

    private void ExecuteTotemPrimaryAction(RpgSessionController rpg, ClassDefinition cls)
    {
        bool hasClass = !string.IsNullOrEmpty(rpg.Progression.ClassId);
        if (!hasClass || rpg.IsDevMode)
        {
            rpg.TrySelectClass(cls.Id);
            return;
        }

        // Class already awakened in standard mode (R-1): open Raízes do Caminho directly.
        rpg.ActiveModal = RpgModalKind.SkillTree;
        rpg.ModalSelectionIndex = 0;
        _events.Publish(new UiFeedback(UiSound.Select));
    }

    private void StepTotemPreviewYaw(int direction)
    {
        float snapped = MathF.Round(_totemPreviewYaw / PreviewStepRadians) * PreviewStepRadians;
        _totemPreviewYaw = MathHelper.WrapAngle(snapped + direction * PreviewStepRadians);
        _events.Publish(new UiFeedback(UiSound.Click));
    }

    private void CycleTotemOutfitAndTalisman(RpgSessionController rpg)
    {
        var outfits = GetUniversalSlotItems(rpg, "outfit");
        var talismans = GetUniversalSlotItems(rpg, "talisman");
        if (_totemPreviewOutfitIndex < 0 && _totemPreviewTalismanIndex < 0)
        {
            _totemPreviewOutfitIndex = outfits.Length > 0 ? 0 : -1;
            _totemPreviewTalismanIndex = talismans.Length > 0 ? 0 : -1;
        }
        else if (outfits.Length > 0 && _totemPreviewOutfitIndex + 1 < outfits.Length)
        {
            _totemPreviewOutfitIndex++;
            if (talismans.Length > 0)
                _totemPreviewTalismanIndex = (_totemPreviewTalismanIndex + 1) % talismans.Length;
        }
        else
        {
            _totemPreviewOutfitIndex = -1;
            _totemPreviewTalismanIndex = -1;
        }
    }

    private CursorState GetClassSelectionCursor(RpgSessionController rpg, TotemScreenLayout totem, Point mouse)
    {
        if (totem.Tab(0).Contains(mouse)
            || totem.Tab(1).Contains(mouse)
            || totem.FooterAction.Contains(mouse))
            return CursorState.Hover;

        if (_totemTab == 1)
            return CursorState.Default;

        if (_totemPreviewDragging
            || totem.BannerGuideButton.Contains(mouse)
            || totem.Stage.Contains(mouse))
            return CursorState.Hover;

        var classes = GetEnabledClasses(rpg);
        for (int i = 0; i < classes.Length; i++)
        {
            if (totem.ClassCard(i).Contains(mouse))
                return CursorState.Hover;
        }

        for (int r = 0; r < 2; r++)
        {
            for (int c = 0; c < 2; c++)
            {
                if (totem.DemoButton(r, c).Contains(mouse))
                    return CursorState.Hover;
            }
        }

        if (classes.Length > 0)
        {
            var cls = classes[Math.Clamp(rpg.ModalSelectionIndex, 0, classes.Length - 1)];
            var weapons = GetClassWeapons(rpg, cls);
            for (int i = 0; i < weapons.Length; i++)
            {
                if (totem.WeaponChip(i, weapons.Length).Contains(mouse))
                    return CursorState.Hover;
            }
            if (totem.OtherSlotChip(0).Contains(mouse)
                || totem.OtherSlotChip(1).Contains(mouse))
                return CursorState.Hover;

            var skills = GetClassSignatureSkills(rpg, cls);
            for (int i = 0; i < skills.Length; i++)
            {
                if (totem.SkillChip(i, skills.Length).Contains(mouse))
                    return CursorState.Hover;
            }
        }

        return CursorState.Default;
    }

    private void DrawTotemFooter(
        SpriteBatch sb,
        RpgSessionController rpg,
        ClassDefinition cls,
        Color elemColor,
        TotemScreenLayout totem,
        Point virtualCursor)
    {
        var panel = totem.Panel;
        _ui.DrawDivider(sb, panel.X + 24, panel.Bottom - 56, panel.Width - 48, AmazoniaUiTheme.AmberFillet * 0.55f);

        string hint = _keys.Hint(_totemTab == 1 ? ControlHints.TotemGuide : ControlHints.TotemPaths);
        int hintRoom = panel.Width - 374;
        _font.Draw(sb, Truncate(hint, hintRoom, 0.42f), new Vector2(panel.X + 24, panel.Bottom - 38), AmazoniaUiTheme.TextSubtle, 0.42f);

        var ctaRect = totem.FooterAction;
        bool ctaHovered = ctaRect.Contains(virtualCursor);

        if (_totemTab == 1)
        {
            _ui.DrawButtonFrame(sb, ctaRect, ctaHovered);
            _ui.DrawRectBorder(sb, ctaRect, 2, AmazoniaUiTheme.AmberBright * (ctaHovered ? 1f : 0.72f));
            AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get("ui.totem.back_to_paths"), ctaRect,
                AmazoniaUiTheme.AmberBright, maxScale: 0.49f, minScale: 0.34f);
            return;
        }

        bool hasClass = !string.IsNullOrEmpty(rpg.Progression.ClassId);
        string ctaLabel = TotemCtaLabel(cls, hasClass, rpg.IsDevMode);

        _ui.DrawButtonFrame(sb, ctaRect, ctaHovered || !hasClass);
        _ui.DrawRectBorder(sb, ctaRect, 2, !hasClass ? elemColor : AmazoniaUiTheme.AmberBright * (ctaHovered ? 1f : 0.75f));
        AmazoniaUiTheme.DrawTextFitted(sb, _font, ctaLabel, new Rectangle(ctaRect.X + 8, ctaRect.Y + 2, ctaRect.Width - 16, ctaRect.Height - 4),
            AmazoniaUiTheme.AmberBright, maxScale: 0.48f, minScale: 0.32f);
    }

    private readonly record struct TotemCtaKey(string ClassId, bool HasClass, bool DevMode, int BindingsVersion);

    private TotemCtaKey _totemCtaKey;
    private string? _totemCtaLabel;

    /// <summary>The footer button label, rebuilt only when the path, its state or the Confirm binding changes.</summary>
    private string TotemCtaLabel(ClassDefinition cls, bool hasClass, bool devMode)
    {
        var key = new TotemCtaKey(cls.Id, hasClass, devMode, _keys.BindingsVersion);
        if (_totemCtaLabel is not null && key == _totemCtaKey)
            return _totemCtaLabel;

        _totemCtaKey = key;
        _totemCtaLabel = !hasClass
            ? _numbers.Template("ui.totem.awaken_cta", cls.DisplayName, _keys.For(GameAction.Confirm))
            : devMode
                ? _numbers.Template("ui.totem.dev_switch_cta", cls.DisplayName)
                : _keys.Hint("ui.totem.open_roots_cta", GameAction.Confirm);
        return _totemCtaLabel;
    }

    private (string ItemId, string ClassId, TotemTooltipPayload Payload)? _totemItemTooltip;
    private (string SkillId, TotemTooltipPayload Payload)? _totemSkillTooltip;

    /// <summary>The hovered weapon / try-on tooltip, built once per hovered piece (not every frame while hovered).</summary>
    private TotemTooltipPayload TotemItemTooltip(RpgSessionController rpg, ItemDefinition item, ClassDefinition cls)
    {
        if (_totemItemTooltip is { } cached &&
            string.Equals(cached.ItemId, item.Id, StringComparison.Ordinal) &&
            string.Equals(cached.ClassId, cls.Id, StringComparison.Ordinal))
            return cached.Payload;

        var payload = BuildTotemItemTooltip(rpg, item, cls);
        _totemItemTooltip = (item.Id, cls.Id, payload);
        return payload;
    }

    /// <summary>The hovered signature skill tooltip, built once per hovered skill.</summary>
    private TotemTooltipPayload TotemSkillTooltip(RpgSessionController rpg, SkillDefinition sk, SkillTreeNodeDefinition node, Color elemColor)
    {
        if (_totemSkillTooltip is { } cached && string.Equals(cached.SkillId, sk.Id, StringComparison.Ordinal))
            return cached.Payload;

        var payload = BuildTotemSkillTooltip(rpg, sk, node, elemColor);
        _totemSkillTooltip = (sk.Id, payload);
        return payload;
    }

    /// <summary>Weapon / try-on tooltip: description, the same stat lines as the Bornal card, reach and path.</summary>
    private TotemTooltipPayload BuildTotemItemTooltip(RpgSessionController rpg, ItemDefinition item, ClassDefinition cls)
    {
        string separator = _text.Get("ui.format.list_separator");
        var body = new System.Text.StringBuilder(item.Description);

        ItemStatsPresenter.Collect(item, broken: false, compared: null, comparedBroken: false, _itemStatLines);
        bool first = true;
        foreach (var line in _itemStatLines)
        {
            if (line.IsZero)
                continue;
            body.Append(first ? "\n" : separator);
            body.Append(_numbers.Template("ui.stat.value_label", line.ValueText, _text.Get(line.LabelKey)));
            first = false;
        }

        if (!string.IsNullOrEmpty(item.CombatRange))
        {
            string range = string.Equals(item.CombatRange, "ranged", StringComparison.OrdinalIgnoreCase)
                ? _text.Get("ui.bag.combat_range.ranged")
                : _text.Get("ui.bag.combat_range.melee");
            string pathText = item.RequiredClassId is null
                ? _text.Get("ui.bag.path_any")
                : rpg.Data.Classes.TryGetValue(item.RequiredClassId, out var reqCls) ? reqCls.DisplayName : cls.DisplayName;
            body.Append('\n')
                .Append(_numbers.Template("ui.stat.label_value", _text.Get("ui.bag.combat_range_label"), range))
                .Append(separator)
                .Append(_numbers.Template("ui.stat.label_value", _text.Get("ui.bag.path_label"), pathText));
        }

        return new TotemTooltipPayload(item.DisplayName, body.ToString(), GetRarityColor(item.Rarity));
    }

    /// <summary>Signature skill tooltip: description plus the same stat lines as the Raízes do Caminho card.</summary>
    private TotemTooltipPayload BuildTotemSkillTooltip(RpgSessionController rpg, SkillDefinition sk, SkillTreeNodeDefinition node, Color elemColor)
    {
        string separator = _text.Get("ui.format.list_separator");
        bool isActive = rpg.IsActiveSkill(sk.Id);
        SkillStatsPresenter.Collect(sk, rpg.SkillEffects.Get(sk.Id), isActive, _numbers, _skillStatLines);

        var stats = new System.Text.StringBuilder();
        if (sk.SapCost > 0f)
            stats.Append(_numbers.Template("ui.stat.label_value", _text.Get("ui.hud.sap"), UiNumberFormat.Whole(sk.SapCost)));
        foreach (var line in _skillStatLines)
        {
            if (stats.Length > 0)
                stats.Append(separator);
            stats.Append(line.ValueText.Length > 0
                ? _numbers.Template("ui.stat.label_value", _text.Get(line.LabelKey), line.ValueText)
                : _text.Get(line.LabelKey));
        }

        string header = _numbers.Template("ui.totem.skill_tooltip_title", sk.DisplayName, _text.Get("ui.hud.level"), UiNumberFormat.Integer(node.RequiredLevel));
        string body = stats.Length > 0 ? string.Concat(sk.Description, "\n", stats.ToString()) : sk.Description;
        return new TotemTooltipPayload(header, body, elemColor);
    }

    private string GetRoleDisplayName(string role) => role.ToLowerInvariant() switch
    {
        "aoe_damage" => _text.Get("ui.totem.role.aoe_damage"),
        "control" => _text.Get("ui.totem.role.control"),
        "ranged" => _text.Get("ui.totem.role.ranged"),
        "stealth" => _text.Get("ui.totem.role.stealth"),
        "agile" => _text.Get("ui.totem.role.agile"),
        _ => role,
    };

    private string GetPrimaryPowerAttributeLabel(ClassDefinition cls)
    {
        var parts = new List<string>(2);
        if (cls.PowerWeightStrength > 0f) parts.Add(_text.Get("ui.attr.strength"));
        if (cls.PowerWeightDexterity > 0f) parts.Add(_text.Get("ui.attr.dexterity"));
        if (cls.PowerWeightVitality > 0f) parts.Add(_text.Get("ui.attr.vitality"));
        if (cls.PowerWeightSpirit > 0f) parts.Add(_text.Get("ui.attr.spirit"));
        return parts.Count > 0 ? string.Join(_text.Get("ui.format.plus_separator"), parts) : _text.Get("ui.attr.strength");
    }

    private string GetSkillBehaviorShortLabel(string? behavior) => behavior?.ToLowerInvariant() switch
    {
        "area_slam" => _text.Get("ui.totem.beh.area"),
        "line_fissure" => _text.Get("ui.totem.beh.line"),
        "self_shield" => _text.Get("ui.totem.beh.shield"),
        "projectile" => _text.Get("ui.totem.beh.projectile"),
        "ground_zone" => _text.Get("ui.totem.beh.zone"),
        "dash_strike" => _text.Get("ui.totem.beh.dash"),
        "stealth_veil" => _text.Get("ui.totem.beh.stealth"),
        "mark_target" => _text.Get("ui.totem.beh.mark"),
        _ => _text.Get("ui.skill.kind_active"),
    };
}
