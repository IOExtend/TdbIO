namespace TdbIO;

/// <summary>A material category stored in a Tekla material catalog.</summary>
public enum MaterialCatalogType
{
    /// <summary>A category without a decoded type code.</summary>
    Unknown = 0,
    /// <summary>Steel.</summary>
    Steel = 1,
    /// <summary>Concrete.</summary>
    Concrete = 2,
    /// <summary>Reinforcing steel.</summary>
    Reinforcement = 3,
    /// <summary>Timber.</summary>
    Timber = 5,
    /// <summary>Miscellaneous materials.</summary>
    Miscellaneous = 6,
}

/// <summary>A stored material definition.</summary>
/// <param name="Offset">The offset of the record marker in the unpacked catalog.</param>
/// <param name="TypeCode">The original material type code.</param>
/// <param name="Name">The catalog name of the material grade.</param>
/// <param name="Alias1">The first alternative name, or an empty string.</param>
/// <param name="Alias2">The second alternative name, or an empty string.</param>
/// <param name="Alias3">The third alternative name, or an empty string.</param>
/// <param name="ProfileDensity">The profile density in kg/m³.</param>
/// <param name="PlateDensity">The plate density in kg/m³.</param>
/// <param name="ElasticModulus">The modulus of elasticity in Pa.</param>
/// <param name="PoissonRatio">The stored Poisson ratio.</param>
/// <param name="ThermalExpansion">The coefficient of thermal expansion per kelvin.</param>
/// <param name="ActiveDesignCode">The stored active design code.</param>
public readonly record struct MaterialCatalogGrade(int Offset, int TypeCode, string Name,
    string Alias1, string Alias2, string Alias3, double ProfileDensity, double PlateDensity,
    double ElasticModulus, double PoissonRatio, double ThermalExpansion, int ActiveDesignCode)
{
    /// <summary>The decoded category of the material grade.</summary>
    public MaterialCatalogType MaterialType => TypeCode is 1 or 2 or 3 or 5 or 6
        ? (MaterialCatalogType)TypeCode
        : MaterialCatalogType.Unknown;
}

/// <summary>A section of the unpacked material catalog.</summary>
/// <param name="Offset">The unpacked offset of the section header.</param>
/// <param name="RowCount">The number of stored records.</param>
/// <param name="RowSize">The body width in bytes, excluding the marker byte.</param>
/// <param name="EncodedRows">The records with their marker bytes.</param>
public readonly record struct MaterialCatalogSection(int Offset, int RowCount, int RowSize, ReadOnlyMemory<byte> EncodedRows);
