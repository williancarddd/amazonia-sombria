namespace AmazoniaSombria.Core.World;

/// <summary>
/// The four seasons of the Mata-Mãe (GDD_DICIONARIO §"As 4 Estações da Mata"), in the order the year
/// runs them. The cycle is global: the whole world floods and drains together.
/// </summary>
public enum Season
{
    /// <summary>High water. The igapó is flooded and the banks are mud.</summary>
    Cheia,

    /// <summary>Water pulling back, leaving exposed silt behind it.</summary>
    Vazante,

    /// <summary>Dry heat. Low water, cracked clay, firm footing.</summary>
    Estio,

    /// <summary>Rain and thunder. Everything soaks and the water climbs again.</summary>
    Tormenta,
}
