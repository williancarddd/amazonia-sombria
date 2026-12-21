using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Session;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Abstractions;

public enum LogLevel
{
    Trace,
    Debug,
    Info,
    Warn,
    Error,
}

public interface ILog
{
    void Write(LogLevel level, string category, string message);
    void Info(string category, string message) => Write(LogLevel.Info, category, message);
    void Warn(string category, string message) => Write(LogLevel.Warn, category, message);
    void Error(string category, string message) => Write(LogLevel.Error, category, message);
}

public interface ITextProvider
{
    string Get(string key);
    bool ContainsKey(string key);
    IReadOnlyDictionary<string, string> AllEntries { get; }
}

public interface ITerrainQuery
{
    /// <summary>Phase 0 single water basin level; the Tiled world uses <see cref="GetWaterDepth"/> instead.</summary>
    float WaterLevelY { get; }

    /// <summary>Phase 0 square world centred on the origin; the Tiled world uses <see cref="WorldMin"/>/<see cref="WorldMax"/>.</summary>
    float WorldHalfSize { get; }

    /// <summary>North-west corner of the walkable terrain domain (x, z).</summary>
    Vector2 WorldMin => new(-WorldHalfSize, -WorldHalfSize);

    /// <summary>South-east corner of the walkable terrain domain (x, z).</summary>
    Vector2 WorldMax => new(WorldHalfSize, WorldHalfSize);

    float GetHeight(float x, float z);
    Vector3 GetNormal(float x, float z);

    /// <summary>Water depth above the ground at (x, z), 0 when dry (wading, GDD Bloco 1 "Água").</summary>
    float GetWaterDepth(float x, float z) => MathF.Max(0f, WaterLevelY - GetHeight(x, z));

    /// <summary>
    /// Depth that decides whether water blocks movement: the base level, without the season's flood pulse,
    /// so a Cheia never closes a route (I-17). Slow-down and footing use <see cref="GetWaterDepth"/>.
    /// </summary>
    float GetBlockingWaterDepth(float x, float z) => GetWaterDepth(x, z);

    /// <summary>
    /// True when moving horizontally between two ground-plane points crosses a terrain-owned lateral barrier
    /// (such as the side railings of a raised bridge deck). Open bridge entrances return false.
    /// </summary>
    bool BlocksHorizontalTransition(float fromX, float fromZ, float toX, float toZ) => false;

    SurfaceMaterial GetSurfaceAt(Vector3 position);
}

public interface IGameDataSource
{
    GameDataSet Load();
}

/// <summary>
/// Storage of the 3 profile slots (§8.19). Reads never crash on a corrupted file: it is quarantined and a clean one
/// takes its place (V29). Other storage failures throw <see cref="SaveStorageException"/>.
/// </summary>
public interface ISaveRepository
{
    /// <summary>True once an unreadable save file was moved aside and replaced by a clean one during this run.</summary>
    bool RecoveredFromCorruptFile { get; }

    bool SlotExists(int slotIndex);
    IReadOnlyList<SaveSlotSummary> ListSlots();
    void CreateProfile(SessionSnapshot snapshot);
    void SaveSnapshot(SessionSnapshot snapshot);
    SessionSnapshot? Load(int slotIndex);
    void DeleteSlot(int slotIndex);
}
