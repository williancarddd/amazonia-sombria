using System.Globalization;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;
using AmazoniaSombria.Core.Missions;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

/// <summary>
/// Bosses always available (V102): the arenas of <see cref="BossArenaDirector"/>, the bodies that stay while the
/// respawn counts down, and what a rematch may leave on a body. A rematch gives no XP or Âmbar; the mission's own
/// fight keeps its rewards.
/// </summary>
public sealed partial class RpgSessionController
{
    public const string LootInteractableKind = "loot";

    private BossArenaDirector _bossArenas = new([], 0f);
    private readonly Dictionary<ActorId, List<LootStack>> _bossLoot = new();
    private readonly List<ActorId> _bodiesToRemove = new();
    private string[] _forestItemIds = [];
    private ActorId? _openLootBody;

    private void InitializeBossArenas()
    {
        _bossArenas = new BossArenaDirector(
            _layout.BossArenas.Where(a => _data.Enemies.TryGetValue(a.EnemyId, out var e) && e.IsBoss).ToArray(),
            _data.GetConstant(BalanceKeys.BossRespawnSeconds));
        // "Found in the forest": whatever lies on the ground of the maps outside a mission.
        _forestItemIds = _layout.Pickups.Where(p => p.MissionId is null && _data.Items.ContainsKey(p.ItemId))
            .Select(p => p.ItemId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }

    public IReadOnlyList<BossArena> BossArenas => _bossArenas.Arenas;

    /// <summary>A fallen boss's body that stays in the world: its respawn is running or its loot is uncollected.</summary>
    public bool IsBossBody(ActorId id) => _bossArenas.IsCurrentCorpse(id) || _bossLoot.ContainsKey(id);

    public bool HasBossLoot(ActorId id) => _bossLoot.ContainsKey(id);

    private void UpdateBossArenas(float dt)
    {
        for (int i = 0; i < _bodiesToRemove.Count; i++)
            RemoveEnemyByActorId(_bodiesToRemove[i]);
        _bodiesToRemove.Clear();

        var active = Missions.GetActiveMission();
        var current = active is null ? null : Missions.GetCurrentObjective(active.Id);
        string? missionBoss = (_missionWorld.Get(current?.Id) as BossWorldBinding)?.Enemy.Id;

        // O-1: master_kaue (reduced to ashes) and void_anhanga (Dead Lights extinguished) never auto-respawn
        // in free-roam arenas; they exist only for M8's scripted objectives so neither clashes with the epilogue.
        bool IsArenaSuppressed(string enemyId) =>
            enemyId == missionBoss ||
            enemyId == "master_kaue" ||
            enemyId == "void_anhanga";

        _bossArenas.Update(dt,
            IsArenaSuppressed,
            id => Actors.TryGet(id) is not null,
            arena => SpawnEnemy(_data.Enemies[arena.EnemyId], PlaceOnGround(arena.Position.X, arena.Position.Y),
                patrolRadiusMeters: 6.0f).Actor.Id,
            RemoveEnemyByActorId,
            HasBossLoot);
    }

    /// <summary>A boss fell. True when it was a rematch, which grants nothing but the chance of loot.</summary>
    private bool OnBossKilled(EnemyUnit boss)
    {
        var id = boss.Actor.Id;
        bool rematch = _bossArenas.IsFreeBoss(id);
        // Removed on the next step: this runs inside the combat that is walking the enemy list.
        if (_bossArenas.NotifyKilled(id, boss.Definition.Id) is { } older && !_bossLoot.ContainsKey(older))
            _bodiesToRemove.Add(older);

        if (!rematch)
            return false;

        var loot = BossLoot.Roll(_rng, _forestItemIds, _data.GetConstant(BalanceKeys.BossLootChance),
            (int)_data.GetConstant(BalanceKeys.BossLootMaxStacks), (int)_data.GetConstant(BalanceKeys.BossLootMaxQuantity));
        if (loot.Count > 0)
        {
            _bossLoot[id] = loot;
            Interactables.Add(new WorldInteractable(LootId(id), LootInteractableKind, _text.Get("ui.interact.loot"),
                boss.Actor.Position, new Color(236, 196, 92), RadiusMeters: 3.0f));
        }
        return true;
    }

    private static string LootId(ActorId id) =>
        string.Create(CultureInfo.InvariantCulture, $"loot_{id.Index}_{id.Generation}");

    // ── Loot panel ──

    public IReadOnlyList<LootStack> OpenLoot =>
        _openLootBody is { } body && _bossLoot.TryGetValue(body, out var loot) ? loot : [];

    private bool TryOpenLoot(string interactableId)
    {
        foreach (var body in _bossLoot.Keys)
        {
            if (LootId(body) != interactableId)
                continue;
            _openLootBody = body;
            ModalSelectionIndex = 0;
            ActiveModal = RpgModalKind.Loot;
            _events.Publish(new UiFeedback(UiSound.Select));
            return true;
        }
        return false;
    }

    /// <summary>Moves one loot slot into the Bornal; it stays on the body when there is no room.</summary>
    public bool TryTakeLoot(int index)
    {
        if (_openLootBody is not { } body || !_bossLoot.TryGetValue(body, out var loot) || (uint)index >= (uint)loot.Count)
            return false;

        var stack = loot[index];
        var item = _data.Items[stack.ItemId];
        if (!Bag.TryAdd(item, stack.Quantity))
        {
            ShowToast(_text.Get("ui.toast.bag_full"));
            _events.Publish(new UiFeedback(UiSound.Error));
            return false;
        }

        loot.RemoveAt(index);
        _events.Publish(new ItemCollected(item.Id, stack.Quantity));
        _events.Publish(new UiFeedback(UiSound.Confirm));
        if (loot.Count == 0)
            EmptyLoot(body);
        return true;
    }

    public void TakeAllLoot()
    {
        for (int i = OpenLoot.Count - 1; i >= 0; i--)
            TryTakeLoot(i);
    }

    /// <summary>The hand and the glow end with the last item; a body whose boss already returned leaves too.</summary>
    private void EmptyLoot(ActorId body)
    {
        _bossLoot.Remove(body);
        _openLootBody = null;
        string id = LootId(body);
        Interactables.RemoveAll(i => i.Kind == LootInteractableKind && i.Id == id);
        if (ActiveModal == RpgModalKind.Loot)
            ActiveModal = RpgModalKind.None;
        if (!_bossArenas.IsCurrentCorpse(body))
            RemoveEnemyByActorId(body);
    }
}
