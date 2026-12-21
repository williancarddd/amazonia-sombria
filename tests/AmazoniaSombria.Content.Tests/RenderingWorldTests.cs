using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Rendering.Lighting;
using AmazoniaSombria.Client.Rendering.Terrain;
using AmazoniaSombria.Client.Rendering.Water;
using AmazoniaSombria.Client.World;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Terrain;
using AmazoniaSombria.Infrastructure.Tiled;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Rendering and world-building rules that need no GPU (R7-18): the sign of the terrain light, the scenery
/// classification, albedo range, wind culling bounds, the water step clock, shader files and forest determinism.
/// </summary>
public sealed class RenderingWorldTests
{
    private static readonly string Root = ContentTestSupport.FindRepoRoot();

    // ---------------------------------------------------------------- lighting (R7-01, V38)

    [Theory]
    [InlineData(12f)]  // noon sun
    [InlineData(9f)]   // morning sun
    [InlineData(16f)]  // afternoon sun
    [InlineData(0f)]   // midnight moon
    [InlineData(23f)]  // forced "night" hour of missions
    public void Flat_ground_faces_the_light_in_the_terrain_shader(float hour)
    {
        var lighting = LightingState.From(new TimeOfDay(startHour: hour));

        // The terrain shader computes max(dot(N, LightDir), 0): flat ground must get a positive term.
        float terrainNdotL = Vector3.Dot(Vector3.Up, TerrainRenderer.ShaderLightDirection(lighting));
        Assert.True(terrainNdotL > 0.1f, $"Flat ground N·L = {terrainNdotL} at {hour} h");

        // BasicEffect lights with -Direction: its Lambert term must equal the shader's (one convention everywhere).
        float basicNdotL = Vector3.Dot(Vector3.Up, -lighting.BasicEffectLightDirection);
        Assert.Equal(terrainNdotL, basicNdotL, 5);

        // So flat ground receives more than ambient light alone.
        var irradiance = lighting.Irradiance(Vector3.Up);
        Assert.True(irradiance.X > lighting.Ambient.X && irradiance.Y > lighting.Ambient.Y && irradiance.Z > lighting.Ambient.Z);
    }

    /// <summary>
    /// The shaders themselves use the same sign (W8 review N7): Lambert is max(dot(N, LightDir), 0) with LightDir pointing
    /// towards the light, in the generator source and in the shipped MGFX files (OpenGL MGFX keeps the GLSL as text).
    /// </summary>
    [Theory]
    [InlineData("terrain_surface", "float ndl = max(dot(normalize(vNormal), normalize(ps_uniforms_vec4[2].xyz)), 0.0);")]
    [InlineData("vegetation_wind", "float ndl = max(dot(norm, lightDir), 0.0);")]
    public void Shader_sources_light_with_the_towards_the_light_convention(string shader, string lambertLine)
    {
        string generator = File.ReadAllText(Path.Combine(Root, "tools", "build_shaders.py"));
        Assert.Contains("LightDir is the direction TOWARDS the sun/moon", generator, StringComparison.Ordinal);
        Assert.Contains(lambertLine, generator, StringComparison.Ordinal);

        string shipped = System.Text.Encoding.Latin1.GetString(
            File.ReadAllBytes(ShaderLoader.PathFor(Path.Combine(Root, "Content"), shader)));
        Assert.Contains(lambertLine, shipped, StringComparison.Ordinal);
        Assert.DoesNotContain("dot(normalize(vNormal), -normalize(", shipped, StringComparison.Ordinal);
        Assert.DoesNotContain("dot(norm, -lightDir)", shipped, StringComparison.Ordinal);
    }

    /// <summary>
    /// The renderer wraps one sampler per texture the terrain shader declares: a texture added to the shader without its
    /// sampler is drawn clamped, as a single flat colour.
    /// </summary>
    [Fact]
    public void Terrain_renderer_wraps_every_texture_the_surface_shader_samples()
    {
        string generator = File.ReadAllText(Path.Combine(Root, "tools", "build_shaders.py"));
        int start = generator.IndexOf("TERRAIN_SURFACE_PS = ", StringComparison.Ordinal);
        string shader = generator[start..generator.IndexOf("def build_terrain_shader", start, StringComparison.Ordinal)];
        int samplers = System.Text.RegularExpressions.Regex.Count(shader, @"uniform sampler2D ps_s\d");

        Assert.Equal(TerrainRenderer.SurfaceSamplerCount, samplers);
    }

    [Fact]
    public void Noon_lights_flat_ground_more_than_a_slope_turned_away_from_the_sun()
    {
        var lighting = LightingState.From(new TimeOfDay(startHour: 12f));
        var awayFromSun = Vector3.Normalize(new Vector3(-lighting.LightDirection.X, 0.35f, -lighting.LightDirection.Z));
        Assert.True(lighting.Lambert(Vector3.Up) > lighting.Lambert(awayFromSun) + 0.3f);
    }

    [Fact]
    public void Lighting_state_scales_come_from_one_place()
    {
        var time = new TimeOfDay(startHour: 10.5f);
        var lighting = LightingState.From(time);
        Assert.Equal(time.AmbientColor * LightingState.AmbientScale, lighting.Ambient);
        Assert.Equal(time.SunLightColor * LightingState.SunScale, lighting.Sun);
        Assert.Equal(time.AmbientColor * LightingState.LeafAmbientScale + time.SunLightColor * LightingState.LeafSunScale, lighting.LeafLight);
        Assert.Equal(time.FogEnd + LightingState.DrawDistancePastFogMetres, lighting.MaxDrawDistance);
    }

    // ---------------------------------------------------------------- albedo (R7-06)

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Terrain_albedo_stays_within_the_byte_range(bool textured)
    {
        foreach (var material in Enum.GetValues<GroundMaterial>())
        {
            foreach (float patch in new[] { 0f, 0.5f, 1f })
            {
                var c = TerrainMeshBuilder.MaterialAlbedo(material, patch, textured);
                Assert.True(c.X is >= 0f and <= 1f && c.Y is >= 0f and <= 1f && c.Z is >= 0f and <= 1f,
                    $"{material} (patch {patch}, textured {textured}) = {c} clips");
            }
        }
    }

    // ---------------------------------------------------------------- classification (R7-02, R7-04, V7 N1)

    private static readonly BoundingBox TallBlock = new(new Vector3(-2.5f, 0f, -2.5f), new Vector3(2.5f, 5.6f, 2.5f));
    private static readonly BoundingBox WideFootprint = new(new Vector3(-2.4f, 0f, -2.4f), new Vector3(2.4f, 1.2f, 2.4f));
    private static readonly BoundingBox TrunkFootprint = new(new Vector3(-0.4f, 0f, -0.4f), new Vector3(0.4f, 1.2f, 0.4f));

    private static SceneryClass Classify(string category, string assetId, BoundingBox bounds, BoundingBox foot,
        NaturePackPart part = NaturePackPart.None, bool foliage = true) =>
        SceneryClassifier.Classify(new SceneryModelInfo(category, assetId, part, bounds, foot, foliage));

    [Theory]
    [InlineData("str_trade_hut")]
    [InlineData("str_stilt_house")]
    [InlineData("str_root_seal")]
    [InlineData("str_ancients_ruins")]
    [InlineData("str_tree_shrine")] // even a structure named like a tree never sways
    public void Structures_are_always_rigid_and_shed_nothing(string assetId)
    {
        var c = Classify(SceneryClassifier.StructureCategory, assetId, TallBlock, TrunkFootprint);
        Assert.Equal(SceneryMotion.Rigid, c.Motion);
        Assert.False(c.ShedsLeaves);
        Assert.True(c.CastsGroundShadow); // taller than a person: contact shadow (R7-03)
    }

    [Theory]
    [InlineData("nat_kapok_tree")]
    [InlineData("nat_brazil_nut_tree")]
    [InlineData("nat_acai_buriti_palm")]
    public void Tree_and_palm_species_sway_and_shed_leaves(string assetId)
    {
        var c = Classify(SceneryClassifier.NatureCategory, assetId, TallBlock, WideFootprint);
        Assert.Equal(SceneryMotion.Canopy, c.Motion);
        Assert.True(c.ShedsLeaves);
        Assert.True(c.CastsGroundShadow);
    }

    [Fact]
    public void Pack_trees_sway_and_shed_while_pack_rocks_stay_still_with_a_shadow()
    {
        var tree = Classify(SceneryClassifier.NatureCategory, VegetationScatter.ReusableNaturePack, TallBlock, TrunkFootprint, NaturePackPart.Tree);
        Assert.Equal(SceneryMotion.Canopy, tree.Motion);
        Assert.True(tree.ShedsLeaves);

        var smallRock = new BoundingBox(new Vector3(-1.5f, 0f, -1.2f), new Vector3(1.5f, 1.9f, 1.2f));
        var rock = Classify(SceneryClassifier.NatureCategory, VegetationScatter.ReusableNaturePack, smallRock, smallRock, NaturePackPart.Rock);
        Assert.Equal(SceneryMotion.Rigid, rock.Motion);
        Assert.True(rock.CastsGroundShadow);

        var bush = Classify(SceneryClassifier.NatureCategory, VegetationScatter.ReusableNaturePack, TallBlock, TrunkFootprint, NaturePackPart.Bush);
        Assert.Equal(SceneryMotion.Bush, bush.Motion);
        Assert.False(bush.CastsGroundShadow);

        var fern = Classify(SceneryClassifier.NatureCategory, VegetationScatter.ReusableNaturePack, TallBlock, TrunkFootprint, NaturePackPart.Fern);
        Assert.Equal(SceneryMotion.Rigid, fern.Motion);
        Assert.False(fern.CastsGroundShadow);
    }

    [Fact]
    public void Nature_shape_rules_split_rocks_bushes_and_bare_trees()
    {
        // A quarry rock fills its footprint: rigid, tall enough for a shadow.
        var quarry = new BoundingBox(new Vector3(-0.9f, 0f, -0.8f), new Vector3(0.9f, 3.0f, 0.8f));
        var rock = Classify(SceneryClassifier.NatureCategory, "nat_quarry_rocks", quarry, quarry);
        Assert.Equal(SceneryMotion.Rigid, rock.Motion);
        Assert.True(rock.CastsGroundShadow);

        // A thorn bush rocks whole, read from its real model: the dense bush fills ~90% of its plan, which the shape
        // rule alone would call a rock (W8 review N1).
        var catalog = new AssetCatalog(Path.Combine(Root, "docs", "GDD_ASSETS.json"), Path.Combine(Root, "Content"));
        string thornObj = catalog.ResolvePath("nat_thorn_bush_vine");
        Assert.True(File.Exists(thornObj), thornObj);
        var (thornBounds, thornFootprint) = ObjModelLoader.ReadBounds(thornObj);
        var thorn = Classify(SceneryClassifier.NatureCategory, "nat_thorn_bush_vine", thornBounds, thornFootprint);
        Assert.Equal(SceneryMotion.Bush, thorn.Motion);
        Assert.False(thorn.CastsGroundShadow);

        // A dead tree bends its branches but has no leaves to shed.
        var dead = Classify(SceneryClassifier.NatureCategory, "nat_dead_hollow_tree", TallBlock, TrunkFootprint, foliage: false);
        Assert.Equal(SceneryMotion.Canopy, dead.Motion);
        Assert.False(dead.ShedsLeaves);

        // Unknown categories never move.
        Assert.Equal(SceneryMotion.Rigid, Classify("sprite_item", "nat_brazil_nut_tree", TallBlock, TrunkFootprint).Motion);

        // New Amazonian rocks and forest props (fallen wood, anthills, termite mounds, igapo roots) stay rigid.
        foreach (string rigidId in new[] { "nat_river_stones", "nat_fallen_wood", "nat_leafcutter_anthill", "nat_termite_mound", "nat_igapo_roots" })
            Assert.Equal(SceneryMotion.Rigid, Classify(SceneryClassifier.NatureCategory, rigidId, TallBlock, TrunkFootprint).Motion);

        // Collision rules: all new Amazonian props are solid rigid blockers; flat/stepped rocks are climbable, monoliths/others are not.
        Assert.True(SceneryCollisionHelper.IsSolidRigidNatureProp("nat_quarry_rocks"));
        Assert.True(SceneryCollisionHelper.IsSolidRigidNatureProp("nat_river_stones"));
        Assert.True(SceneryCollisionHelper.IsSolidRigidNatureProp("nat_fallen_wood"));
        Assert.True(SceneryCollisionHelper.IsSolidRigidNatureProp("nat_leafcutter_anthill"));
        Assert.True(SceneryCollisionHelper.IsSolidRigidNatureProp("nat_termite_mound"));
        Assert.True(SceneryCollisionHelper.IsSolidRigidNatureProp("nat_igapo_roots"));
        Assert.False(SceneryCollisionHelper.IsSolidRigidNatureProp("nat_brazil_nut_tree"));

        Assert.True(SceneryCollisionHelper.IsClimbableRock("nat_river_stones", "Content/Nature/Rocks/river_stone_01.obj"));
        Assert.True(SceneryCollisionHelper.IsClimbableRock("nat_quarry_rocks", "Content/Nature/Rocks/quarry_rock_02.obj"));
        Assert.True(SceneryCollisionHelper.IsClimbableRock("nat_quarry_rocks", "Content/Nature/Rocks/quarry_rock_03.obj"));
        Assert.True(SceneryCollisionHelper.IsClimbableRock("nat_quarry_rocks", "Content/Nature/Rocks/quarry_rock_05.obj"));
        Assert.False(SceneryCollisionHelper.IsClimbableRock("nat_quarry_rocks", "Content/Nature/Rocks/quarry_rock_01.obj"));
        Assert.False(SceneryCollisionHelper.IsClimbableRock("nat_quarry_rocks", "Content/Nature/Rocks/quarry_rock_04.obj"));
        Assert.False(SceneryCollisionHelper.IsClimbableRock("nat_fallen_wood", "Content/Nature/Foliage/fallen_wood_01.obj"));

        var rotated = SceneryCollisionHelper.ComputeRotatedBoundsBlocker(
            new BoundingBox(new Vector3(-2f, -0.1f, -1f), new Vector3(2f, 1.5f, 1f)),
            new Vector3(10f, 0f, 20f), scale: 1f, yaw: MathF.PI * 0.5f, sinkY: 0.1f, walkableTop: true);
        Assert.InRange(rotated.Max.X - rotated.Min.X, 1.7f, 1.9f);
        Assert.InRange(rotated.Max.Z - rotated.Min.Z, 3.5f, 3.7f);
    }

    [Fact]
    public void Catalog_scenery_models_classify_as_expected()
    {
        var catalog = new AssetCatalog(Path.Combine(Root, "docs", "GDD_ASSETS.json"), Path.Combine(Root, "Content"));
        foreach (var entry in catalog.Entries.Values)
        {
            if (entry.Category != SceneryClassifier.StructureCategory)
                continue;
            var c = Classify(entry.Category, entry.Id, TallBlock, WideFootprint);
            Assert.Equal(SceneryMotion.Rigid, c.Motion);
        }

        foreach (var id in new[] { "nat_kapok_tree", "nat_brazil_nut_tree", "nat_acai_buriti_palm", "nat_dead_hollow_tree" })
        {
            Assert.Equal(SceneryClassifier.NatureCategory, catalog.Entries[id].Category);
            Assert.Equal(SceneryMotion.Canopy, Classify(catalog.Entries[id].Category, id, TallBlock, WideFootprint).Motion);
        }
    }

    // ---------------------------------------------------------------- wind and culling (R7-07, R7-11)

    [Fact]
    public void Canopy_cull_bounds_cover_the_largest_wind_displacement()
    {
        var bounds = new BoundingBox(new Vector3(-2.5f, 0f, -2.2f), new Vector3(2.5f, 5.4f, 2.2f));
        var model = new StaticObjModel([], [], bounds, TrunkFootprint, 999f);
        var batch = new SceneryBatch(model,
            new SceneryModelInfo(SceneryClassifier.NatureCategory, "nat_brazil_nut_tree", NaturePackPart.None, bounds, TrunkFootprint, true),
            isStructure: false, capacity: 1);
        const float scale = 1.6f;
        int i = batch.Add(Matrix.CreateScale(scale) * Matrix.CreateTranslation(100f, 3f, 50f), Vector3.One, Vector3.One);
        var inst = batch.Instances[i];

        // Worst case of the shader at a full gust: crown lean over the whole crown height plus every flutter term.
        float crownHeight = batch.CrownShape.Y;
        float worstHorizontal = (WindField.CanopyLeanRadians * crownHeight + WindField.CanopyFlutterMetres * 1.55f) * scale;
        Assert.True(inst.CullBounds.Min.X <= inst.Bounds.Min.X - worstHorizontal + 1e-4f);
        Assert.True(inst.CullBounds.Max.Z >= inst.Bounds.Max.Z + worstHorizontal - 1e-4f);

        // Rigid models are culled by their own bounds.
        var rigid = new SceneryBatch(model,
            new SceneryModelInfo(SceneryClassifier.StructureCategory, "str_trade_hut", NaturePackPart.None, bounds, TrunkFootprint, true),
            isStructure: true, capacity: 1);
        int r = rigid.Add(Matrix.Identity, Vector3.One, Vector3.One);
        Assert.Equal(rigid.Instances[r].Bounds, rigid.Instances[r].CullBounds);
    }

    [Fact]
    public void Wind_sway_matches_the_shader_constants_and_scales_with_the_gust()
    {
        var wind = new WindField();
        wind.Update(3.7f);
        var p = new Vector3(12f, 0f, 40f);
        float phase = wind.Time * WindField.SwaySpeedRadPerS + p.X * WindField.PhasePerMetreX + p.Z * WindField.PhasePerMetreZ;
        float expected = (MathF.Sin(phase) * 0.86f + MathF.Sin(phase * 1.6f + 0.8f) * 0.14f) * wind.Strength;
        Assert.Equal(expected, wind.SwayAt(p), 5);
        Assert.InRange(MathF.Abs(wind.SwayAt(p, WindField.BushSwaySpeedRadPerS)), 0f, wind.Strength + 1e-5f);
    }

    [Fact]
    public void Vegetation_shader_reads_sway_speed_and_phase_from_uniforms()
    {
        string source = File.ReadAllText(Path.Combine(Root, "tools", "build_shaders.py"));
        Assert.Contains("float treePhase = time + ox * shape.z + oz * shape.w;", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ox * 0.11", source, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- water clock (R7-05)

    [Theory]
    [InlineData(1f / 144f)]
    [InlineData(1f / 60f)]
    [InlineData(1f / 30f)]
    public void Water_runs_sixty_steps_per_second_at_any_frame_rate(float frameSeconds)
    {
        var clock = new FixedStepAccumulator(WaterFluidSimulation.StepSeconds, WaterFluidSimulation.MaxStepsPerFrame);
        int steps = 0;
        int frames = (int)MathF.Round(2f / frameSeconds); // two seconds
        for (int f = 0; f < frames; f++)
        {
            clock.Add(frameSeconds);
            steps += clock.ConsumeSteps();
        }
        Assert.InRange(steps, 119, 120);
    }

    [Fact]
    public void Water_clock_caps_a_stall_instead_of_bursting()
    {
        var clock = new FixedStepAccumulator(1f / 60f, 4);
        clock.Add(0.5f);
        Assert.Equal(4, clock.ConsumeSteps());
        Assert.True(clock.PendingSeconds < 1f / 60f);
        Assert.Equal(0, clock.ConsumeSteps());
        clock.Add(-1f);
        clock.Add(float.NaN);
        Assert.Equal(0, clock.ConsumeSteps());
    }

    // ---------------------------------------------------------------- shaders and orphans (R7-08, V47)

    [Fact]
    public void Every_runtime_shader_is_shipped_and_no_orphan_shader_remains()
    {
        string dir = Path.Combine(Root, "Content", "Shaders");
        var shipped = Directory.GetFiles(dir, "*.mgfx").Select(f => Path.GetFileNameWithoutExtension(f)!).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(ShaderLoader.RuntimeShaders.ToHashSet(StringComparer.Ordinal), shipped);
        foreach (string name in ShaderLoader.RuntimeShaders)
        {
            byte[] head = File.ReadAllBytes(ShaderLoader.PathFor(Path.Combine(Root, "Content"), name))[..4];
            Assert.Equal("MGFX"u8.ToArray(), head);
        }
        Assert.False(Directory.Exists(Path.Combine(Root, "Content", "Models")), "Content/Models only held the orphan firefly model (V47).");
    }

    [Fact]
    public void Nature_pack_files_resolve_through_the_catalog()
    {
        var catalog = new AssetCatalog(Path.Combine(Root, "docs", "GDD_ASSETS.json"), Path.Combine(Root, "Content"));
        string tree = catalog.ResolvePackFile(VegetationScatter.ReusableNaturePack, "Trees", "CommonTree_1.obj");
        Assert.True(File.Exists(tree), tree);
        Assert.True(File.Exists(catalog.ResolvePackFile(VegetationScatter.ReusableNaturePack, "Textures", "Bark_NormalTree.png")));
        Assert.Throws<KeyNotFoundException>(() => catalog.ResolvePackFile(VegetationScatter.ReusableNaturePack, "Structures", "x.obj"));
        Assert.True(File.Exists(catalog.ResolvePath("tex_ground_forest")));
    }

    [Fact]
    public void Scenery_collision_sizes_are_seeded_balance_constants()
    {
        using var db = ContentTestSupport.OpenSeededContentDatabase(Root);
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT id, value FROM balance_constants WHERE id LIKE 'world_%'";
        var values = new Dictionary<string, double>(StringComparer.Ordinal);
        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
                values[reader.GetString(0)] = reader.GetDouble(1);
        }

        var d = SceneryCollisionProfile.Default;
        Assert.Equal(d.TreeTrunkRadiusMetres, (float)values["world_tree_trunk_radius_m"], 4);
        Assert.Equal(d.TreeTrunkHeightMetres, (float)values["world_tree_trunk_height_m"], 4);
        Assert.Equal(d.LandmarkTrunkRadiusMetres, (float)values["world_landmark_trunk_radius_m"], 4);
        Assert.Equal(d.LandmarkTrunkHeightMetres, (float)values["world_landmark_trunk_height_m"], 4);
        Assert.Equal(d.RockWidthShare, (float)values["world_rock_blocker_width_share"], 4);
        Assert.Equal(d.RockHeightShare, (float)values["world_rock_blocker_height_share"], 4);
        Assert.Equal(d.RockMinHeightMetres, (float)values["world_rock_blocker_min_height_m"], 4);
        Assert.Equal(d.FootprintShare, (float)values["world_footprint_blocker_share"], 4);
        Assert.Equal(d.PlantBlockingHeightMetres, (float)values["world_plant_blocking_height_m"], 4);
        Assert.Equal(d.LandmarkHealthMultiplier, (float)values["world_landmark_health_mult"], 4);
        Assert.Equal(d.TreeHealthMinHeightMetres, (float)values["world_tree_health_min_height_m"], 4);
    }

    // ---------------------------------------------------------------- forest determinism (§8.20.8, R7-18)

    /// <summary>
    /// Golden FNV-1a hash of every map's scatter. A change here means the forest itself changed: if that was intended
    /// (new scatter areas, a new species), update the hash in the same PR and say so; otherwise it is a regression.
    /// The hashes hold on every OS: the Poisson sampler uses <see cref="VegetationScatter.PortableUnitVector"/> instead of
    /// the C runtime's MathF.Cos/Sin, whose last bit differs between glibc and the Windows CRT (W8 review B2). A 1-ulp
    /// change of every Tiled ellipse/rotation sine was checked to leave these hashes unchanged.
    /// </summary>
    private static readonly Dictionary<string, (int Count, ulong Hash)> GoldenScatter = new(StringComparer.Ordinal)
    {
        ["ancients_edge"] = (1571, 0x18E939AFEA894874UL),
        ["jaguar_village"] = (1946, 0x1D5CE65C756EFD37UL),
        ["lights_crater"] = (228, 0x59137D8C1BDE71F2UL),
        ["master_clearing"] = (659, 0x483E0A4D94077815UL),
        ["season_igapo"] = (2558, 0xEE19014E5546D903UL),
        ["thorn_village"] = (2129, 0x592B2031CF918752UL),
        ["water_quarry"] = (1358, 0xD7BE3BDF923E7894UL),
    };

    [Fact]
    public void No_vegetation_grows_on_a_clear_path()
    {
        var (world, field) = ReadWorldWithRelief();
        Assert.NotEmpty(world.ClearPaths);

        foreach (var point in VegetationScatter.Generate(world, field).Where(p => p.Layer != ScatterLayer.Floating))
        {
            foreach (var path in world.ClearPaths)
            {
                for (int i = 1; i < path.Points.Count; i++)
                {
                    var a = path.Points[i - 1];
                    var ab = path.Points[i] - a;
                    float t = Math.Clamp(Vector2.Dot(point.Position - a, ab) / ab.LengthSquared(), 0f, 1f);
                    Assert.True(Vector2.Distance(point.Position, a + ab * t) >= path.WidthMeters * 0.5f - 0.001f,
                        $"{point.AssetId} at {point.Position} stands on {path.Name}");
                }
            }
        }
    }

    [Fact]
    public void Boss_arenas_stand_on_firm_ground_and_far_enough_apart_to_fight_one_at_a_time()
    {
        var (world, field) = ReadWorldWithRelief();
        Assert.Equal(["master_kaue", "voice_echo", "void_anhanga"], world.BossArenas.Select(a => a.EnemyId).Order(StringComparer.Ordinal));

        foreach (var arena in world.BossArenas)
        {
            var p = arena.Position;
            Assert.True(field.GetWaterSurface(p.X, p.Y) is null, $"{arena.EnemyId}: arena in water");
            Assert.True(AmazoniaSombria.Core.Movement.SlopeRules.IsPropGround(field.GetGroundNormal(p.X, p.Y)), $"{arena.EnemyId}: arena on a steep slope");
            foreach (var other in world.BossArenas.Where(o => o != arena))
                Assert.True(Vector2.Distance(p, other.Position) > 40f, $"{arena.EnemyId} and {other.EnemyId} are too close");
        }
    }

    [Fact]
    public void Forest_scatter_is_deterministic_per_map()
    {
        var (world, field) = ReadWorldWithRelief();
        var first = VegetationScatter.Generate(world, field);
        var second = VegetationScatter.Generate(world, field);
        Assert.Equal(first.Count, second.Count);
        Assert.Equal(HashPoints(first), HashPoints(second));

        var perMap = PerMapHashes(world, first);
        var report = string.Join(Environment.NewLine, perMap.OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => $"[\"{kv.Key}\"] = ({kv.Value.Count}, 0x{kv.Value.Hash:X16}UL),"));
        Assert.True(GoldenScatter.Keys.ToHashSet().SetEquals(perMap.Keys), report);
        foreach (var (zone, golden) in GoldenScatter)
        {
            Assert.True(golden == perMap[zone],
                $"Scatter of '{zone}' changed: {perMap[zone].Count} points, hash 0x{perMap[zone].Hash:X16}. Current values:{Environment.NewLine}{report}");
        }
    }

    [Fact]
    public void Portable_unit_vector_matches_the_runtime_trig_and_wraps_every_quadrant()
    {
        for (int i = -2000; i <= 2000; i++)
        {
            float angle = i * 0.00731f;
            var v = VegetationScatter.PortableUnitVector(angle);
            Assert.InRange(MathF.Abs(v.X - MathF.Cos(angle)), 0f, 2e-7f);
            Assert.InRange(MathF.Abs(v.Y - MathF.Sin(angle)), 0f, 2e-7f);
        }

        Assert.Equal(new Vector2(1f, 0f), VegetationScatter.PortableUnitVector(0f));
        Assert.Equal(VegetationScatter.PortableUnitVector(1.234f), VegetationScatter.PortableUnitVector(1.234f));
    }

    private static (WorldLayout World, TerrainField Field) ReadWorldWithRelief()
    {
        string worldFile = Path.Combine(Root, "Content", "World", "amazonia.world");
        string project = Path.Combine(Root, "content-src", "tiled", "amazonia.tiled-project");
        string r16 = Path.Combine(Root, "Content", "World", "terrain_height.r16");
        string meta = Path.Combine(Root, "Content", "World", "terrain_height.json");
        var heights = File.Exists(r16) && File.Exists(meta) ? HeightfieldReader.Read(r16, meta) : null;
        var world = new TiledWorldReader(project, tilesetFallbackDirectory: null).Read(worldFile, heights);
        return (world, new TerrainField(world));
    }

    private static Dictionary<string, (int Count, ulong Hash)> PerMapHashes(WorldLayout world, List<ScatterPoint> points)
    {
        var result = world.Regions.ToDictionary(r => r.ZoneId, _ => (Count: 0, Hash: FnvOffset), StringComparer.Ordinal);
        foreach (var p in points)
        {
            var region = world.Regions.First(r => p.Position.X >= r.Bounds.X && p.Position.X < r.Bounds.MaxX
                                                  && p.Position.Y >= r.Bounds.Z && p.Position.Y < r.Bounds.MaxZ);
            var (count, hash) = result[region.ZoneId];
            result[region.ZoneId] = (count + 1, Mix(hash, p));
        }
        return result;
    }

    private const ulong FnvOffset = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;

    private static ulong HashPoints(List<ScatterPoint> points)
    {
        ulong hash = FnvOffset;
        foreach (var p in points)
            hash = Mix(hash, p);
        return hash;
    }

    /// <summary>Folds one point into the hash; floats are quantised (mm, 1e-4) so the hash pins the forest, not rounding noise.</summary>
    private static ulong Mix(ulong hash, in ScatterPoint p)
    {
        hash = Fold(hash, p.AssetId);
        hash = Fold(hash, (long)p.Layer);
        hash = Fold(hash, (long)MathF.Round(p.Position.X * 1000f));
        hash = Fold(hash, (long)MathF.Round(p.Position.Y * 1000f));
        hash = Fold(hash, (long)MathF.Round(p.Scale * 10000f));
        hash = Fold(hash, (long)MathF.Round(p.Yaw * 10000f));
        hash = Fold(hash, (long)MathF.Round(p.Shade * 10000f));
        return Fold(hash, p.VariantRoll);
    }

    private static ulong Fold(ulong hash, string text)
    {
        foreach (char ch in text)
            hash = (hash ^ ch) * FnvPrime;
        return hash;
    }

    private static ulong Fold(ulong hash, long value)
    {
        for (int i = 0; i < 8; i++)
        {
            hash = (hash ^ (byte)(value >> (i * 8))) * FnvPrime;
        }
        return hash;
    }
    // ---------------------------------------------------------------- world building split (R7-12, PI-11)

    [Fact]
    public void World_building_is_split_into_three_collaborators_and_the_world_builder_draws_nothing()
    {
        // The three collaborators exist (a compile-time reference) and the old partial files are gone.
        Assert.Equal("TerrainMeshBuilder", typeof(TerrainMeshBuilder).Name);
        Assert.Equal("WaterMeshBuilder", typeof(WaterMeshBuilder).Name);
        Assert.Equal("SceneryPlacement", typeof(SceneryPlacement).Name);
        string worldFolder = Path.Combine(Root, "src", "AmazoniaSombria.Client", "World");
        Assert.Empty(Directory.GetFiles(worldFolder, "WorldBuilder.*.cs"));

        // No Draw* facade: the pass renderers are called with the data the collaborators hold.
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static
                    | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        Assert.DoesNotContain(typeof(WorldBuilder).GetMethods(flags), m => m.Name.StartsWith("Draw", StringComparison.Ordinal));
    }

    [Fact]
    public void The_ui_font_emblem_and_surface_textures_resolve_through_the_catalog()
    {
        var catalog = new AssetCatalog(Path.Combine(Root, "docs", "GDD_ASSETS.json"), Path.Combine(Root, "Content"));

        Assert.True(File.Exists(catalog.ResolvePath("font_ui")), "font_ui");
        Assert.True(File.Exists(catalog.ResolvePath("app_icon")), "app_icon");
        foreach (string file in new[] { "ui_wood.png", "ui_bark.png", "ui_leather.png", "ui_paper.png", "ui_parchment.png" })
            Assert.True(File.Exists(catalog.ResolveInFolder("ui_surface_textures", file)), file);
    }

    [Fact]
    public void The_fixed_content_files_without_a_catalog_id_resolve_to_real_files()
    {
        string content = Path.Combine(Root, "Content");

        Assert.True(File.Exists(ContentFiles.CameraConfigFile(content)));
        Assert.True(File.Exists(ContentFiles.AtmospheresFile(content)));
        Assert.True(File.Exists(ContentFiles.FirefliesFile(content)));
        Assert.True(File.Exists(Path.Combine(ContentFiles.WorldDirectory(content), "amazonia.world")));
        Assert.True(Directory.Exists(ContentFiles.SfxDirectory(content)));
        Assert.True(Directory.Exists(ContentFiles.VoicesDirectory(content)));
        Assert.True(Directory.Exists(ContentFiles.AmbienceDirectory(content)));
    }

    [Fact]
    public void Only_client_assets_builds_paths_into_the_content_folders_it_owns()
    {
        // §9.2 / I-19: files of Content/ are reached through the catalog or ContentFiles, never by a path built in a scene.
        string client = Path.Combine(Root, "src", "AmazoniaSombria.Client");
        string assets = Path.Combine(client, "Assets") + Path.DirectorySeparatorChar;
        var builders = new System.Text.RegularExpressions.Regex(
            "Path\\.Combine\\([^;]*\"(Rendering|Audio|World|Fonts|Localization)\"", System.Text.RegularExpressions.RegexOptions.Compiled);

        var offenders = Directory.EnumerateFiles(client, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.StartsWith(assets, StringComparison.Ordinal) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => builders.IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(client, f))
            .ToList();

        Assert.True(offenders.Count == 0, "Content paths built outside Client/Assets: " + string.Join(", ", offenders));
    }
}
