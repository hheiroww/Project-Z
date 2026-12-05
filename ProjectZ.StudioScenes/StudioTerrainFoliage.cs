namespace ProjectZ.StudioScenes;

public enum StudioTerrainTreeSpecies { Mixed, Pine, Broadleaf }

public sealed record StudioTerrainFoliage
{
    public bool Enabled { get; init; } = true;
    public StudioTerrainTreeSpecies TreeSpecies { get; init; }
    public float TreeDensity { get; init; } = .38f;
    public float TreeSize { get; init; } = 1;
    public float GrassCoverage { get; init; } = .28f;
    public float GrassHeight { get; init; } = 1;
    public float RockDensity { get; init; } = .24f;
    public float RockSize { get; init; } = 1;

    internal void Validate()
    {
        if (!Enum.IsDefined(TreeSpecies)) throw new InvalidDataException("The terrain tree species is unknown.");
        SceneRanges.Check(TreeDensity, 0, 1, "Tree density");
        SceneRanges.Check(TreeSize, .25f, 3, "Tree size");
        SceneRanges.Check(GrassCoverage, 0, 1, "Grass coverage");
        SceneRanges.Check(GrassHeight, .25f, 3, "Grass height");
        SceneRanges.Check(RockDensity, 0, 1, "Rock density");
        SceneRanges.Check(RockSize, .25f, 3, "Rock size");
    }
}

/// <summary>The scene's painted height field in world coordinates. Transparent pixels leave the generated terrain intact.</summary>
public sealed record StudioTerrainReliefMap
{
    public string Image { get; init; } = "";
    public float CenterX { get; init; }
    public float CenterZ { get; init; }
    public float Width { get; init; } = 3.2f;
    public float Depth { get; init; } = 3.2f;
    public float Strength { get; init; } = .5f;
    public float ZeroLevel { get; init; } = .5f;

    internal void Validate()
    {
        StudioSceneFile.CheckRelativeTerrainTexture(Image);
        SceneRanges.Check(CenterX, -1000000, 1000000, "Painted relief center X");
        SceneRanges.Check(CenterZ, -1000000, 1000000, "Painted relief center Z");
        SceneRanges.Check(Width, .05f, 100000, "Painted relief width");
        SceneRanges.Check(Depth, .05f, 100000, "Painted relief depth");
        SceneRanges.Check(Strength, 0, 2, "Painted relief strength");
        SceneRanges.Check(ZeroLevel, 0, 1, "Painted relief zero level");
    }
}
