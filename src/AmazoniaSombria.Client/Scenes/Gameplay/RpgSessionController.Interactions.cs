#if DEBUG
using AmazoniaSombria.Client.Debug;
#endif
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Dialogue;
using AmazoniaSombria.Core.Economy;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;
using AmazoniaSombria.Core.Missions;
using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.Perception;
using AmazoniaSombria.Core.Progression;
using AmazoniaSombria.Core.Session;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgSessionController
{
    /// <summary>
    /// Fogueira de Pedra whose modal is (or was last) open. Opening the modal only inspects a fire: the respec checks read
    /// this id, while <see cref="ActiveCampfireId"/> (the respawn and saved fire) changes only when the player rests there
    /// or arrives there by the Rito das Cinzas (V31).
    /// </summary>
    public string? InspectedCampfireId { get; private set; }

    public bool CanCastHotbarSlot(int slotIndex, out SkillDefinition? skill)
    {
        skill = null;
        if (PlayerActor.Abilities is null || slotIndex < 0 || slotIndex >= AbilitySetComponent.HotbarSize)
            return false;

        string? skillId = PlayerActor.Abilities.Hotbar[slotIndex];
        if (string.IsNullOrEmpty(skillId) || !_data.Skills.TryGetValue(skillId, out skill))
            return false;

        return AbilityCaster.CanCast(PlayerActor, skillId);
    }

    public bool TryCastHotbarSlot(int slotIndex, Vector3 aimWorldPoint)
    {
        if (PlayerActor.Abilities is null || slotIndex < 0 || slotIndex >= AbilitySetComponent.HotbarSize)
            return false;

        string? skillId = PlayerActor.Abilities.Hotbar[slotIndex];
        if (string.IsNullOrEmpty(skillId))
            return false;

        Vector3 groundedAim = new(aimWorldPoint.X, _terrain.GetHeight(aimWorldPoint.X, aimWorldPoint.Z), aimWorldPoint.Z);
        Vector3 dir = groundedAim - PlayerActor.Position;
        dir.Y = 0f;
        var bonuses = Equipment.ComputeActiveBonuses(_data);
        bool cast = AbilityCaster.TryCast(
            PlayerActor,
            skillId,
            dir,
            Actors,
            Combat,
            Difficulty,
            Session.SimulatedSeconds,
            bonuses.AttackPower,
            target => target.Id == PlayerActor.Id ? bonuses.Defense : 0f,
            aimWorldPoint: groundedAim,
            sampleTerrainHeight: _terrain.GetHeight);

        // V104: a skill plants the player's feet for its whole timeline; jump, dodge and death release it.
        if (cast)
            CancelPickupChannel();
        if (cast && AbilityCaster.TryGetCastDefinition(skillId, out var definition))
        {
            var timeline = definition.Parameters.Timeline;
            _movementLockRemaining = MathF.Max(
                _movementLockRemaining,
                timeline.WindupSeconds + timeline.ActiveSeconds + timeline.RecoverySeconds);
        }

        return cast;
    }

    public bool TryQuickConsume(string itemId)
    {
        int slot = Bag.FindFirstSlot(itemId);
        if (slot < 0)
            return false;

        return TryConsumeExtract(slot, playErrorSound: true);
    }

    /// <summary>
    /// Drinks the extract in <paramref name="bagSlot"/>. While the shared extract cooldown runs (V04) the refusal shows
    /// a toast with the time left, so a key press that seems ignored is explained.
    /// </summary>
    private bool TryConsumeExtract(int bagSlot, bool playErrorSound)
    {
        if (!ExtractCooldown.IsReady && PlayerActor.Health is { IsAlive: true } && IsExtract(Bag.GetSlot(bagSlot)))
        {
            ShowToast(Numbers.Template("ui.toast.extract_cooldown", Numbers.SecondsFixed1(ExtractCooldown.RemainingSeconds)));
            if (playErrorSound)
                _events.Publish(new UiFeedback(UiSound.Error));
            return false;
        }

        return ConsumableService.TryConsumeFromBag(PlayerActor, Bag, bagSlot, _data, ExtractCooldown, _events);
    }

    /// <summary>A healing extract: what the shared extract cooldown gates (same rule as <see cref="ConsumableService"/>).</summary>
    private bool IsExtract(ItemStack? stack) =>
        stack is not null &&
        _data.Items.TryGetValue(stack.ItemId, out var def) &&
        string.Equals(def.ItemType, "consumable", StringComparison.OrdinalIgnoreCase) &&
        (def.HealHealthAmount > 0f || def.HealSapAmount > 0f);

    /// <summary>
    /// Activates the player's combat/exploration tool: the owned tool with an active use in the data
    /// (<see cref="ActiveToolId"/>, today the Cabaça de Fumaça — P26), the same one the HUD shows.
    /// Invisibility and cooldown come from the tool's typed effect (<see cref="ItemEffects"/>, validated at load).
    /// </summary>
    public bool TryUseActiveTool()
    {
        if (PlayerActor.Health is not { IsAlive: true })
            return false;

        if (ActiveToolId is not { } toolId ||
            ItemEffects.Get(toolId) is not { InvisibilitySeconds: { } invisSeconds, CooldownSeconds: { } cooldownSeconds })
        {
            ShowToast(_text.Get("ui.toast.no_tool"));
            _events.Publish(new UiFeedback(UiSound.Error));
            return false;
        }

        if (_smokeGourdCooldown > 0f)
        {
            ShowToast(Numbers.Template("ui.toast.smoke_gourd_cooldown", Numbers.Seconds(MathF.Ceiling(_smokeGourdCooldown))));
            _events.Publish(new UiFeedback(UiSound.Error));
            return false;
        }

        _smokeGourdCooldown = cooldownSeconds;
        PlayerActor.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Invisible, invisSeconds, 1f, toolId));

        // Break enemy pursuit immediately so the player can slip past patrols or reposition.
        for (int i = 0; i < Enemies.Count; i++)
        {
            Enemies[i].Awareness.Reset();
            Enemies[i].Brain.ClearProvocation();
            Enemies[i].Brain.Context.TargetVisible = false;
            Enemies[i].Actor.HasDetectedPlayer = false;
        }

        _events.Publish(new ToolUsed(PlayerActor.Id, toolId, PlayerActor.Position, HidesUser: invisSeconds > 0f));
        _events.Publish(new UiFeedback(UiSound.Confirm));
        ShowToast(Numbers.Template("ui.toast.smoke_gourd_used", Numbers.Seconds(invisSeconds)));
        return true;
    }

    public WorldInteractable? FindNearestInteractable()
    {
        WorldInteractable? nearestGameplay = null;
        float bestGameplayDistSq = float.MaxValue;
        WorldInteractable? nearestNature = null;
        float bestNatureDistSq = float.MaxValue;

        for (int i = 0; i < Interactables.Count; i++)
        {
            var item = Interactables[i];
            if (!IsInteractionInRange(item))
                continue;

            float dx = item.Position.X - PlayerActor.Position.X;
            float dz = item.Position.Z - PlayerActor.Position.Z;
            float distSq = dx * dx + dz * dz;

            if (item.Kind == NatureInteractableKind)
            {
                if (distSq < bestNatureDistSq)
                {
                    bestNatureDistSq = distSq;
                    nearestNature = item;
                }
            }
            else if (distSq < bestGameplayDistSq)
            {
                bestGameplayDistSq = distSq;
                nearestGameplay = item;
            }
        }
        return nearestGameplay ?? nearestNature;
    }

    public WorldInteractable? FindInteractableAt(Vector3 worldPoint, float cursorRadiusMeters)
    {
        WorldInteractable? bestGameplay = null;
        float bestGameplayDistSq = cursorRadiusMeters * cursorRadiusMeters;
        WorldInteractable? bestNature = null;
        float bestNatureDistSq = bestGameplayDistSq;

        for (int i = 0; i < Interactables.Count; i++)
        {
            var item = Interactables[i];
            float dx = item.Position.X - worldPoint.X;
            float dz = item.Position.Z - worldPoint.Z;
            float distSq = dx * dx + dz * dz;

            if (item.Kind == NatureInteractableKind)
            {
                if (distSq <= bestNatureDistSq)
                {
                    bestNatureDistSq = distSq;
                    bestNature = item;
                }
            }
            else if (distSq <= bestGameplayDistSq)
            {
                bestGameplayDistSq = distSq;
                bestGameplay = item;
            }
        }
        return bestGameplay ?? bestNature;
    }

    public bool TryInteractWithNearest()
    {
        var nearest = FindNearestInteractable();
        return nearest is not null && TryInteractWith(nearest.Key);
    }

    public WorldInteractable? ResolveInteraction(WorldInteractionKey key)
    {
        for (int i = 0; i < Interactables.Count; i++)
        {
            if (Interactables[i].Key == key)
                return Interactables[i];
        }
        return null;
    }

    public bool IsInteractionInRange(WorldInteractable target)
    {
        float dx = target.Position.X - PlayerActor.Position.X;
        float dz = target.Position.Z - PlayerActor.Position.Z;
        return dx * dx + dz * dz <= target.RadiusMeters * target.RadiusMeters;
    }

    public bool TryInteractWith(WorldInteractionKey key)
    {
        var target = ResolveInteraction(key);
        if (target is null || !IsInteractionInRange(target) || IsPlayerDying)
            return false;

        switch (target.Kind)
        {
            case "totem":
                ActiveModal = RpgModalKind.ClassSelection;
                ModalSelectionIndex = ResolveCurrentClassSelectionIndex();
                _events.Publish(new UiFeedback(UiSound.Select));
                return true;

            case "campfire":
                InspectedCampfireId = target.Id;
                ActiveModal = RpgModalKind.Campfire;
                ModalSelectionIndex = 0;
                _events.Publish(new UiFeedback(UiSound.Select));
                return true;

            case "shop":
                if (TryStartShopMissionDialogue(target.Id))
                    return true;

                ActiveShopId = target.Id;
                ActiveModal = RpgModalKind.Shop;
                ModalSelectionIndex = 0;
                _events.Publish(new UiFeedback(UiSound.Select));
                return true;

            case "marker_dialogue":
                return TryStartMarkerDialogue(target.Id);

            case "npc":
                return StartNpcDialogue(target.Id);

            case "pickup":
                return TryTakePickup(target.Id);

            case LootInteractableKind:
                return TryOpenLoot(target.Id);

            case "clue":
                // Investigating again replays the trace without a new journal entry (DialogueRunner keeps the set).
                if (Dialogue.TryStart(target.Id, _data, _events))
                {
                    ActiveModal = RpgModalKind.Dialogue;
                    _events.Publish(new UiFeedback(UiSound.Select));
                    return true;
                }
                return false;

            case "escort":
                if (ActiveEscort is not null && !ActiveEscort.IsFollowing && !ActiveEscort.IsRescued)
                {
                    ActiveEscort.IsFollowing = true;
                    Interactables.RemoveAll(i => i.Kind == "escort");
                    ShowToast(_text.Get("ui.toast.escort_started"), 4.2f);
                    _events.Publish(new UiFeedback(UiSound.Confirm));
                    return true;
                }
                return false;

            case "seal_stone":
                return TryAlignSealStone(target);

            case NatureInteractableKind:
                if (NatureLoreCatalog.TryGet(target.Id, out var entry))
                {
                    ActiveNatureEntry = entry;
                    ActiveModal = RpgModalKind.NatureNote;
                    _events.Publish(new UiFeedback(UiSound.Select));
                    return true;
                }
                return false;
        }

        return false;
    }

    private int ResolveCurrentClassSelectionIndex()
    {
        if (string.IsNullOrEmpty(Progression.ClassId))
            return 0;

        int index = 0;
        foreach (var cls in _data.Classes.Values)
        {
            if (!cls.IsEnabled)
                continue;
            if (string.Equals(cls.Id, Progression.ClassId, StringComparison.Ordinal))
                return index;
            index++;
        }
        return 0;
    }

    public bool TrySelectClass(string classId, bool suppressToastAndAudio = false)
    {
        bool devSwitch = IsDevMode;
        if (devSwitch)
        {
            if (!_data.Classes.TryGetValue(classId, out var devCls) || !devCls.IsEnabled)
                return false;
        }
        else if (!Progression.TryAssignClass(classId, _data))
        {
            return false;
        }

        var cls = _data.Classes[classId];
        var attrs = new AttributesComponent(cls.BaseStrength, cls.BaseDexterity, cls.BaseVitality, cls.BaseSpirit);
        var (maxHealth, maxSap) = GetMaximumVitals(cls, attrs);
        var health = new HealthComponent(maxHealth);
        var sap = new SapPoolComponent(maxSap);
        var abilities = new AbilitySetComponent();

        // Replace player actor keeping current position & Id slot clean
        Vector3 pos = PlayerActor.Position;
        float yaw = PlayerActor.YawRadians;
        Actors.Remove(PlayerActor.Id);
        PlayerActor = Actors.Register(new Actor("player", Faction.Player, pos)
        {
            YawRadians = yaw,
            ClassDef = cls,
            Attributes = attrs,
            Health = health,
            Sap = sap,
            Abilities = abilities,
        });

        // Equip starting weapon
        if (!string.IsNullOrEmpty(cls.StartingWeaponId) && _data.Items.TryGetValue(cls.StartingWeaponId, out var weapon))
        {
            Equipment.TryEquipDirect(new ItemStack(weapon.Id, 1, weapon.MaxDurability), _data);

        }

#if DEBUG
        if (devSwitch)
        {
            DevMode.ApplyClassKit(this, classId);
        }
        else
#endif
        {
            // Unlock Lv1 root node for this class (recorded in Progression so R-6 and R-7 stay consistent)
            SkillTreeService.GrantStartingRootNode(Progression, abilities, _data);
        }

        RefreshPlayerVitals(fill: true);
        Missions.NotifyTrigger(new MissionTrigger("choose_class", classId, 1, pos));
        if (!suppressToastAndAudio)
        {
            ShowToast(_text.Get("ui.toast.class_chosen"));
            _events.Publish(new UiFeedback(UiSound.Confirm));
        }

        // If choosing the path made a step current that owes its guidance (M1: Kauê's post-Totem instructions,
        // reminder_on_start in data), it plays now; the same rule plays it when the step completes out of order.
        ActiveModal = RpgModalKind.None;
        if (suppressToastAndAudio)
            Missions.DiscardDueGuidance();
        else
            TryStartDueGuidance();
        return true;
    }

    /// <summary>
    /// Rests at the Fogueira de Pedra in interaction range and saves there (the campfire modal and the QuickSave key, V01):
    /// full Sangue and Seiva, the fire becomes the respawn point (beside it, as on load) and joins the discovered fires.
    /// Away from every fire nothing happens and a toast asks the player to get close to one. Returns true when the
    /// profile was written.
    /// </summary>
    public bool SaveAtCampfire()
    {
        if (IsPlayerDying || PlayerActor.Health is not { IsAlive: true })
        {
            _events.Publish(new UiFeedback(UiSound.Error));
            return false;
        }

        if (IsPlayerInCombat)
        {
            ShowToast(_text.Get("ui.toast.cannot_act_in_combat"));
            _events.Publish(new UiFeedback(UiSound.Error));
            return false;
        }

        var fire = ResolveRestingCampfire();
        if (fire is null)
        {
            ShowToast(_text.Get("ui.toast.save_needs_campfire"));
            _events.Publish(new UiFeedback(UiSound.Error));
            return false;
        }

        PlayerActor.Health?.ResetFull();
        PlayerActor.Sap?.Restore(PlayerActor.Sap.Max);
        Session.RestAtCampfire(
            fire.Id,
            AshRiteService.ResolveArrivalPosition(new Vector2(fire.Position.X, fire.Position.Z), _terrain));

        switch (Saves.Save(SaveTrigger.Campfire))
        {
            case SaveResult.Created or SaveResult.Updated:
                ShowToast(_text.Get("ui.toast.saved"));
                _events.Publish(new CampfireSaved(fire.Id, fire.Position));
                _events.Publish(new UiFeedback(UiSound.Confirm));
                return true;

            case SaveResult.Skipped:
                // Nothing to write yet (no Caminho chosen) or no save file this session (R4-05).
                ShowToast(string.IsNullOrEmpty(Progression.ClassId)
                    ? _text.Get("ui.toast.save_skipped_needs_path")
                    : _text.Get("ui.toast.save_skipped"));
                _events.Publish(new UiFeedback(UiSound.Confirm));
                return false;

            default:
                ShowToast(_text.Get("ui.toast.save_failed"));
                _events.Publish(new UiFeedback(UiSound.Error));
                return false;
        }
    }

    /// <summary>The campfire being inspected in its modal, else the nearest campfire within interaction range.</summary>
    private WorldInteractable? ResolveRestingCampfire()
    {
        if (ActiveModal == RpgModalKind.Campfire && InspectedCampfireId is { } inspected)
        {
            var open = Interactables.FirstOrDefault(i =>
                i.Kind == "campfire" && string.Equals(i.Id, inspected, StringComparison.Ordinal));
            if (open is not null && IsInteractionInRange(open))
                return open;
        }

        WorldInteractable? nearest = null;
        float bestDistSq = float.MaxValue;
        foreach (var item in Interactables)
        {
            if (item.Kind != "campfire" || !IsInteractionInRange(item))
                continue;
            float dx = item.Position.X - PlayerActor.Position.X;
            float dz = item.Position.Z - PlayerActor.Position.Z;
            float distSq = dx * dx + dz * dz;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                nearest = item;
            }
        }
        return nearest;
    }

    public (bool CanPerform, string? FailureReason, int CooldownRemainingSeconds) GetCampfireRespecStatus()
    {
        if (string.IsNullOrEmpty(Progression.ClassId) ||
            PlayerActor.Attributes is null ||
            PlayerActor.Abilities is null ||
            !_data.Classes.ContainsKey(Progression.ClassId))
        {
            return (false, "class_not_selected", 0);
        }

        if (InspectedCampfireId is null || !_data.Campfires.TryGetValue(InspectedCampfireId, out var campfire))
            return (false, "campfire_disallows_respec", 0);

        if (RespecService.CanRespec(Progression, campfire, PlayedSeconds, _data, out var reason))
            return (true, null, 0);

        int remaining = 0;
        if (string.Equals(reason, "respec_on_cooldown", StringComparison.Ordinal))
            remaining = Math.Max(1, (int)Math.Ceiling(RespecService.GetRemainingCooldownSeconds(Progression, PlayedSeconds, _data)));

        return (false, reason, remaining);
    }

    public bool TryPerformCampfireRespec()
    {
        var (canPerform, reason, remainingSec) = GetCampfireRespecStatus();
        if (!canPerform ||
            string.IsNullOrEmpty(Progression.ClassId) ||
            PlayerActor.Attributes is null ||
            PlayerActor.Abilities is null ||
            InspectedCampfireId is null ||
            !_data.Campfires.TryGetValue(InspectedCampfireId, out var campfire) ||
            !_data.Classes.TryGetValue(Progression.ClassId, out var cls))
        {
            ShowToast(FormatRespecBlockedToast(reason, remainingSec));
            _events.Publish(new UiFeedback(UiSound.Error));
            return false;
        }

        Vector3 campfirePosition = Interactables
            .FirstOrDefault(i => string.Equals(i.Id, InspectedCampfireId, StringComparison.Ordinal))
            ?.Position
            ?? new Vector3(campfire.WorldX ?? PlayerActor.Position.X, campfire.WorldY ?? PlayerActor.Position.Y, campfire.WorldZ ?? PlayerActor.Position.Z);

        bool ok = RespecService.TryPerformRespec(
            Progression,
            PlayerActor.Attributes,
            PlayerActor.Abilities,
            cls,
            campfire,
            PlayedSeconds,
            _data,
            out var execReason,
            events: _events,
            actorId: PlayerActor.Id,
            campfirePosition: campfirePosition,
            playerPosition: PlayerActor.Position);

        // Success is announced by the screen that asked, which names the Raízes key from the live bindings.
        if (ok)
        {
            RefreshPlayerVitals();
            return true;
        }
        ShowToast(FormatRespecBlockedToast(execReason, remainingSec));
        _events.Publish(new UiFeedback(UiSound.Error));
        return false;
    }

    private string FormatRespecBlockedToast(string? reason, int remainingSec) => reason switch
    {
        "class_not_selected" => _text.Get("ui.toast.respec_needs_class"),
        "respec_on_cooldown" => Numbers.Template("ui.toast.respec_cooldown", UiNumberFormat.Clock(remainingSec)),
        _ => _text.Get("ui.toast.respec_blocked"),
    };

    private float _ashRiteChannelRemaining;
    private string? _ashRiteChannelZoneId;

    /// <summary>Counts the Rito's channel down; it breaks when the player is hurt into combat or dies, and works when it ends.</summary>
    private void TickAshRiteChannel(float dt)
    {
        if (_ashRiteChannelRemaining <= 0f)
            return;
        if (IsPlayerInCombat || IsPlayerDying || PlayerActor.Health is not { IsAlive: true })
        {
            _ashRiteChannelRemaining = 0f;
            ShowToast(_text.Get("ui.toast.ash_rite_interrupted"));
            _events.Publish(new UiFeedback(UiSound.Error));
            return;
        }

        _ashRiteChannelRemaining -= dt;
        if (_ashRiteChannelRemaining > 0f)
            return;
        _ashRiteChannelRemaining = 0f;
        if (_ashRiteChannelZoneId is { } zone)
            TryPerformAshRite(zone, channelDone: true);
    }

    public IReadOnlyList<VillageBaseDestination> GetVillageBaseDestinations() =>
        AshRiteService.GetVillageBaseDestinations(_data, _layout, RootSeals, CurrentZoneId);

    public bool TryOpenAshRiteFromScroll()
    {
        if (FindOwnedTeleportScrollId() is null)
        {
            ShowToast(_text.Get("ui.toast.ash_scroll_required"));
            _events.Publish(new UiFeedback(UiSound.Error));
            return false;
        }
        ActiveModal = RpgModalKind.AshRite;
        ModalSelectionIndex = 0;
        _events.Publish(new UiFeedback(UiSound.Select));
        return true;
    }

    private string? FindOwnedTeleportScrollId() => _data.Items.Values
        .Where(item => string.Equals(ItemEffects.Get(item.Id).WorldAction, "ash_rite", StringComparison.Ordinal))
        .OrderBy(item => item.Id, StringComparer.Ordinal)
        .FirstOrDefault(item => Bag.CountOf(item.Id) > 0)?.Id;

    public bool CanPerformAshRiteToZone(string targetZoneId) =>
        !IsPlayerDying &&
        PlayerActor.Health is { IsAlive: true } &&
        FindOwnedTeleportScrollId() is not null &&
        AshRiteService.CanTeleportToZone(
            targetZoneId, _data, _layout, RootSeals, PlayedSeconds, Session.LastAshRitePlayedSeconds,
            out _, out _, out _);

    /// <summary>
    /// Invokes the Rito das Cinzas to teleport the player to an unlocked village's Fogueira de Pedra.
    /// Boss arenas (e.g. lights_crater) and sealed zones are rejected by AshRiteService.
    /// </summary>
    public bool TryPerformAshRite(string targetZoneId) => TryPerformAshRite(targetZoneId, channelDone: false);

    /// <summary>The Rito takes <c>ash_rite_channel_s</c> to work (0 = at once): in combat it is refused, and it breaks if combat or death comes first.</summary>
    private bool TryPerformAshRite(string targetZoneId, bool channelDone)
    {
        if (!channelDone && _ashRiteChannelRemaining > 0f)
            return false; // already being invoked
        if (IsPlayerInCombat)
        {
            ShowToast(_text.Get("ui.toast.cannot_act_in_combat"));
            _events.Publish(new UiFeedback(UiSound.Error));
            return false;
        }

        string? scrollItemId = FindOwnedTeleportScrollId();
        if (scrollItemId is null)
        {
            ShowToast(_text.Get("ui.toast.ash_scroll_required"));
            _events.Publish(new UiFeedback(UiSound.Error));
            return false;
        }
        if (IsPlayerDying || PlayerActor.Health is not { IsAlive: true })
        {
            _events.Publish(new UiFeedback(UiSound.Error));
            return false;
        }

        if (!AshRiteService.CanTeleportToZone(
                targetZoneId, _data, _layout, RootSeals, PlayedSeconds, Session.LastAshRitePlayedSeconds,
                out var dest, out var reason, out int remainingSec) ||
            dest is null)
        {
            string msg = string.Equals(reason, "ash_rite_on_cooldown", StringComparison.Ordinal)
                ? Numbers.Template("ui.toast.ash_rite_cooldown", UiNumberFormat.Clock(remainingSec))
                : _text.Get("ui.toast.ash_rite_blocked");
            ShowToast(msg);
            _events.Publish(new UiFeedback(UiSound.Error));
            return false;
        }

        float channelSeconds = AshRiteService.GetChannelSeconds(_data);
        if (!channelDone && channelSeconds > 0f)
        {
            _ashRiteChannelRemaining = channelSeconds;
            _ashRiteChannelZoneId = targetZoneId;
            ActiveModal = RpgModalKind.None;
            ShowToast(_text.Get("ui.toast.ash_rite_channeling"));
            return true;
        }

        Vector3 fromPosition = PlayerActor.Position;
        Vector3 arrival = AshRiteService.ResolveArrivalPosition(dest.CampfirePosition, _terrain);

        if (!Bag.TryRemove(scrollItemId, 1))
            return false;

        _pendingAttackRemaining = -1f;
        Session.CompleteAshRite(dest.CampfireId, dest.ZoneId, arrival);
        PlayerActor.Position = arrival;
        _pendingTeleportTarget = arrival;
        ActiveModal = RpgModalKind.None;

        _events.Publish(new AshRitePerformed(dest.ZoneId, dest.CampfireId, fromPosition, arrival));
        ShowToast(Numbers.Template("ui.toast.ash_rite_done", dest.ZoneDisplayName));
        return true;
    }
}
