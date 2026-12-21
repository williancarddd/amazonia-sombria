using System.Globalization;
using System.Text.Json;
#if DEBUG
using AmazoniaSombria.Client.Debug;
#endif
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
    /// <summary>Fogueiras de Pedra the player has rested at, saved in <c>player_discovered_campfires</c>.</summary>
    public IReadOnlyCollection<string> DiscoveredCampfireIds => Session.DiscoveredCampfireIds;

    /// <summary>
    /// Snapshot for <see cref="Saves"/>: null before the class is chosen (no profile to write yet). A player caught in
    /// the death sequence is saved as already respawned at the last campfire, as the respawn would leave them (in the
    /// campfire's zone, not the one they fell in).
    /// </summary>
    private SessionSnapshot? CaptureSnapshot()
    {
        if (string.IsNullOrEmpty(Progression.ClassId))
            return null;

        var snap = BuildSnapshot();
        if (IsPlayerDying || PlayerActor.Health is { IsAlive: false })
        {
            snap = snap with
            {
                CurrentZoneId = RespawnZoneId(),
                WorldX = RespawnPosition.X,
                WorldY = RespawnPosition.Y,
                WorldZ = RespawnPosition.Z,
                CurrentHealth = PlayerActor.Health?.Max ?? snap.CurrentHealth,
                CurrentSap = PlayerActor.Sap?.Max ?? snap.CurrentSap,
            };
        }
        return snap;
    }

    public SessionSnapshot BuildSnapshot()
    {
        var inv = new List<InventorySlotSnapshot>();
        for (int i = 0; i < Bag.Capacity; i++)
        {
            if (Bag.GetSlot(i) is { } st)
                inv.Add(new InventorySlotSnapshot(i, st.ItemId, st.Quantity, st.CurrentDurability));
        }

        var eq = Equipment.EquippedItems
            .Select(kv => new EquipmentSlotSnapshot(kv.Key.ToString().ToLowerInvariant(), kv.Value.ItemId, kv.Value.CurrentDurability))
            .ToArray();

        var skills = new List<UnlockedSkillSnapshot>();
        if (PlayerActor.Abilities is not null)
        {
            foreach (string skillId in PlayerActor.Abilities.UnlockedSkills)
            {
                string sourceType = _data.Skills.TryGetValue(skillId, out var sDef) ? sDef.GrantSource : "skill_tree";
                string? nodeId = Progression.UnlockedNodeIds.FirstOrDefault(nId =>
                    _data.SkillTreeNodes.TryGetValue(nId, out var n) && string.Equals(n.SkillId, skillId, StringComparison.Ordinal));
                int? hotbar = null;
                for (int i = 0; i < AbilitySetComponent.HotbarSize; i++)
                {
                    if (string.Equals(PlayerActor.Abilities.Hotbar[i], skillId, StringComparison.Ordinal))
                    {
                        hotbar = i + 1;
                        break;
                    }
                }
                skills.Add(new UnlockedSkillSnapshot(skillId, sourceType, nodeId, hotbar));
            }
        }

        var missionSnaps = _data.Missions.Keys
            .Select(id => new MissionProgressSnapshot(id, Missions.GetStatus(id).ToString().ToLowerInvariant(), Missions.IsFailed(id)))
            .ToArray();

        var objectiveSnaps = new List<ObjectiveProgressSnapshot>();
        foreach (var mission in _data.Missions.Values)
        {
            foreach (var obj in mission.Objectives)
            {
                if (Missions.GetObjectiveProgress(mission.Id, obj.Id) is { } prog)
                    objectiveSnaps.Add(new ObjectiveProgressSnapshot(obj.Id, prog.CurrentCount, prog.IsCompleted));
            }
        }

        var attrs = PlayerActor.Attributes is not null
            ? new AttributeBlock(PlayerActor.Attributes.BaseStrength, PlayerActor.Attributes.BaseDexterity,
                PlayerActor.Attributes.BaseVitality, PlayerActor.Attributes.BaseSpirit)
            : new AttributeBlock(PreClassAttribute(), PreClassAttribute(), PreClassAttribute(), PreClassAttribute());

        var shopSnaps = ShopState.AllPurchases
            .Select(p => new ShopPurchaseSnapshot(p.ShopId, p.ItemId, p.Count))
            .ToArray();

        return new SessionSnapshot(
            Session.SlotIndex,
            ProfileName,
            Progression.ClassId ?? string.Empty,
            Difficulty.Id,
            Progression.Level,
            Progression.Xp,
            Progression.UnspentAttributePoints,
            Progression.UnspentSkillPoints,
            PlayerActor.Health?.Current ?? _data.GetConstant(BalanceKeys.PreClassHealth),
            PlayerActor.Sap?.Current ?? _data.GetConstant(BalanceKeys.PreClassSap),
            Wallet.Amber,
            CurrentZoneId,
            ActiveCampfireId,
            PlayerActor.Position.X,
            PlayerActor.Position.Y,
            PlayerActor.Position.Z,
            _getTimeOfDayHours?.Invoke() ?? 10.5f,
            (int)PlayedSeconds,
            (int)Progression.LastRespecPlayedSeconds,
            DeathCount,
            _gameVersion,
            attrs,
            inv,
            eq,
            RootSeals.UnlockedZones.ToArray(),
            Session.DiscoveredCampfireIds.Order(StringComparer.Ordinal).ToArray(),
            skills,
            Tools.Tools.ToArray(),
            shopSnaps,
            missionSnaps,
            objectiveSnaps,
            Dialogue.DiscoveredClueDialogueIds.ToArray(),
            Collectibles.CollectedKeys.ToArray(),
            _alignedSealStones.ToArray(),
            _pendingMissionRewards.ToArray(),
            SeasonNormalizedYear: _getSeasonNormalizedYear?.Invoke(),
            LastAshRitePlayedSec: Session.LastAshRiteSaveSeconds);
    }

    /// <summary>
    /// D11 maximum Vitality and Sap from <see cref="DerivedStats"/>. Before a path is chosen at the Totem the
    /// protagonist keeps the vitals it was created with, so there is no fallback formula here.
    /// </summary>
    private (float Health, float Sap) GetMaximumVitals(ClassDefinition? path, AttributesComponent attributes) =>
        path is not null
            ? (_stats.MaxHealth(path, attributes, Progression.Level), _stats.MaxSap(path, attributes))
            : (PlayerActor.Health?.Max ?? 0f, PlayerActor.Sap?.Max ?? 0f);

    public void RefreshPlayerVitals(bool fill = false, bool healDelta = false)
    {
        if (PlayerActor.ClassDef is not { } path || PlayerActor.Attributes is not { } attributes)
            return;

        Equipment.SyncAttributes(attributes, _data);
        var (health, sap) = GetMaximumVitals(path, attributes);
        PlayerActor.Health?.ResizeMax(health, healDelta);
        PlayerActor.Sap?.ResizeMax(sap);
        if (fill)
        {
            PlayerActor.Health?.ResetFull();
            PlayerActor.Sap?.Restore(sap);
        }
    }

    public bool TryAllocatePlayerAttribute(string attribute)
    {
        if (PlayerActor.Attributes is not { } attributes ||
            !LevelingService.TryAllocateAttribute(Progression, attributes, attribute))
            return false;

        RefreshPlayerVitals();
        return true;
    }

    public void ApplySnapshot(SessionSnapshot snap)
    {
        ArgumentNullException.ThrowIfNull(snap);

        Session.RestoreFrom(snap);
        Wallet.SetBalance(snap.AmberBalance);

        // Resume where the player was when the game saved (campfire or closing the game, D38). Deaths still send the
        // player back to the last Fogueira de Pedra. A position the current map no longer accepts (outside every
        // region or in water too deep to wade, e.g. after a map edit) falls back to that campfire.
        Vector3? besideFire = ResolveBesideCampfire(snap.LastCampfireId);
        var saved = new Vector2(snap.WorldX, snap.WorldZ);
        Vector3 restoredPos = IsValidResumePosition(saved) || besideFire is null
            ? new Vector3(saved.X, _terrain.GetHeight(saved.X, saved.Y), saved.Y)
            : besideFire.Value;
        Session.SetPlayerPositions(restoredPos, besideFire ?? restoredPos);

        var unlockedNodeIds = (snap.UnlockedSkills ?? [])
            .Where(s => !string.IsNullOrEmpty(s.TreeNodeId))
            .Select(s => s.TreeNodeId!)
            .ToArray();

        Progression.RestoreFromSnapshot(
            snap.ClassId,
            snap.Level,
            snap.CurrentXp,
            snap.UnspentAttributePts,
            snap.UnspentSkillPts,
            snap.LastRespecPlayedSec,
            unlockedNodeIds);

        ClassDefinition? cls = _data.Classes.TryGetValue(snap.ClassId, out var c) ? c : null;
        var attrs = new AttributesComponent(snap.Attributes.Strength, snap.Attributes.Dexterity, snap.Attributes.Vitality, snap.Attributes.Spirit);
        var abilities = new AbilitySetComponent();

        if (snap.UnlockedSkills is not null)
        {
            foreach (var sk in snap.UnlockedSkills)
            {
                abilities.Unlock(sk.SkillId);
                if (sk.HotbarSlot is >= 1 and <= AbilitySetComponent.HotbarSize)
                    abilities.EquipToSlot(sk.HotbarSlot.Value - 1, sk.SkillId);
            }
            RestoreSlotsBeyondHotbar(abilities, snap.UnlockedSkills);
            Progression.RestoreClaimedGiftsFromSkills(abilities.UnlockedSkills, _data);
        }

        // Restore equipment first so attribute bonuses are reflected in max Health/Sap
        foreach (var eq in snap.Equipment)
        {
            if (_data.Items.ContainsKey(eq.ItemId))
                Equipment.TryEquipDirect(new ItemStack(eq.ItemId, 1, eq.CurrentDurability), _data);
        }
        Equipment.SyncAttributes(attrs, _data);

        var (maxHp, maxSap) = GetMaximumVitals(cls, attrs);
        var health = new HealthComponent(maxHp);
        health.RestoreCurrent(snap.CurrentHealth);
        var sap = new SapPoolComponent(maxSap);
        sap.RestoreCurrent(snap.CurrentSap);

        Actors.Remove(PlayerActor.Id);
        PlayerActor = Actors.Register(new Actor("player", Faction.Player, restoredPos)
        {
            ClassDef = cls,
            Attributes = attrs,
            Health = health,
            Sap = sap,
            Abilities = abilities,
        });

        Bag.Clear();
        foreach (var item in snap.Inventory)
            Bag.RestoreSlot(item.BagSlot, new ItemStack(item.ItemId, item.Quantity, item.CurrentDurability ?? 0));
        Bag.Compact();

        if (snap.Tools is not null)
        {
            foreach (var t in snap.Tools)
                Tools.Add(t);
        }

        if (snap.ShopPurchases is not null)
            ShopState.RestorePurchases(snap.ShopPurchases.Select(p => (p.ShopId, p.ItemId, p.PurchasedCount)));

        RootSeals.RestoreUnlockedZones(snap.UnlockedZones);

        if (snap.Missions is not null && snap.Missions.Count > 0)
        {
            var mList = new List<(string, MissionStatus)>();
            foreach (var m in snap.Missions)
            {
                if (Enum.TryParse<MissionStatus>(m.Status, ignoreCase: true, out var st))
                    mList.Add((m.MissionId, st));
            }
            var oList = (snap.Objectives ?? []).Select(o => (o.ObjectiveId, o.CurrentCount));
            Missions.RestoreState(mList, oList, snap.Missions.Where(m => m.Failed).Select(m => m.MissionId));
        }

        RestorePuzzleProps(snap.AlignedSealStones);
        _pendingMissionRewards.Clear();
        foreach (var id in (snap.PendingMissionRewards ?? []).Distinct(StringComparer.Ordinal))
        {
            if (Missions.GetStatus(id) == MissionStatus.Completed && _data.Missions.ContainsKey(id))
                _pendingMissionRewards.Add(id);
        }
        if (snap.DiscoveredClues is not null)
            Dialogue.RestoreClues(snap.DiscoveredClues, _data);
        Collectibles.Restore(snap.CollectedPickups);
        _missionStamp++;

        // Last, once the Bornal, path, puzzle stones and pickups are back: an objective the save already satisfies
        // out of order advances now, so a profile stuck by R2-01/R2-02 resumes (it may complete a mission, which grants
        // its rewards through OnMissionCompleted with the restored player in place).
        Missions.ReconcileActiveMissions();
    }

    /// <summary>
    /// A skill saved in a hotbar slot this build does not have (V58: 4 slots) takes the first free slot, in slot order,
    /// or stays off the hotbar when none is free: the same rule as the v6 -> v7 save migration, so a restored skill is
    /// never equipped where no key casts it and the HUD shows no cell.
    /// </summary>
    private static void RestoreSlotsBeyondHotbar(AbilitySetComponent abilities, IReadOnlyList<UnlockedSkillSnapshot> skills)
    {
        foreach (var sk in skills
            .Where(s => s.HotbarSlot > AbilitySetComponent.HotbarSize)
            .OrderBy(s => s.HotbarSlot)
            .ThenBy(s => s.SkillId, StringComparer.Ordinal))
        {
            if (abilities.IsEquipped(sk.SkillId))
                continue;
            for (int slot = 0; slot < AbilitySetComponent.HotbarSize; slot++)
            {
                if (abilities.Hotbar[slot] is null)
                {
                    abilities.EquipToSlot(slot, sk.SkillId);
                    break;
                }
            }
        }
    }

    /// <summary>Zone of <see cref="RespawnPosition"/>, the zone a respawned player is saved in.</summary>
    private string RespawnZoneId() => _regions.ZoneAt(RespawnPosition.X, RespawnPosition.Z) ?? CurrentZoneId;

    /// <summary>
    /// The respawn spot of a Fogueira de Pedra: beside the fire on the ground, the one rule shared by resting, loading
    /// and the Rito das Cinzas (<see cref="AshRiteService.ResolveArrivalPosition"/>). Null when the map has no such fire.
    /// </summary>
    private Vector3? ResolveBesideCampfire(string campfireId)
    {
        var fire = _layout.Campfires.FirstOrDefault(c => string.Equals(c.CampfireId, campfireId, StringComparison.Ordinal));
        return fire is null ? null : AshRiteService.ResolveArrivalPosition(fire.Position, _terrain);
    }

    private bool IsValidResumePosition(Vector2 position) =>
        float.IsFinite(position.X) && float.IsFinite(position.Y) &&
        _regions.ZoneAt(position.X, position.Y) is not null &&
        _wading?.Blocks(_terrain.GetWaterDepth(position.X, position.Y)) != true;

    private int PreClassAttribute() => (int)_data.GetConstant(BalanceKeys.PreClassAttributePoints);

    private void InitializePlayer(Vector3 spawn)
    {
        // A new journey's profile name (R5-07); a loaded snapshot replaces it in ApplySnapshot.
        Session.ProfileName = _text.Get("ui.profiles.default_name");
        PlayerActor = Actors.Register(new Actor("player", Faction.Player, spawn)
        {
            // Before a path is chosen at the Totem (D11): the stand-in body from balance_constants.
            Health = new HealthComponent(_data.GetConstant(BalanceKeys.PreClassHealth)),
            Sap = new SapPoolComponent(_data.GetConstant(BalanceKeys.PreClassSap)),
            Attributes = new AttributesComponent(PreClassAttribute(), PreClassAttribute(), PreClassAttribute(), PreClassAttribute()),
            Abilities = new AbilitySetComponent(),
        });

        if (_data.Items.TryGetValue("dragonblood_extract", out var heal))
            Bag.TryAdd(heal, 2);
        if (_data.Items.TryGetValue("guarana_broth", out var sap))
            Bag.TryAdd(sap, 2);
        if (_data.Items.TryGetValue("repair_scroll", out var repair))
            Bag.TryAdd(repair, 1);
    }
}
