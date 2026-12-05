using System.Numerics;

namespace ProjectZ.StudioScenes;

internal static class TerrainFoliage
{
    private const int TreeLimit = 19;
    private const int RockLimit = 24;
    private const int GrassLimit = 72;
    private const float CellSize = .21f;

    internal static (SceneVertex[] Vertices, int[] Indices) Build(TerrainGeometry chunk, StudioTerrain terrain, StudioTerrainFoliage foliage, bool detailed)
    {
        var ground = terrain.Material;
        var grass = StudioColor.Decode(ground.GrassColor);
        var rock = StudioColor.Decode(ground.RockColor);
        var soil = StudioColor.Decode(ground.SoilColor);
        var mesh = new Mesh();
        var region = chunk.Region;
        var trees = 0;
        var rocks = 0;
        var tufts = 0;
        var minX = region.X - region.Extent;
        var minZ = region.Z - region.Extent;
        for (var iz = (int)MathF.Floor(minZ / CellSize); iz < (region.Z + region.Extent) / CellSize; iz++)
        for (var ix = (int)MathF.Floor(minX / CellSize); ix < (region.X + region.Extent) / CellSize; ix++)
        {
            float Scatter(int salt) => TerrainGeometry.Hash(ix, iz, unchecked(terrain.Seed + salt));
            var x = (ix + .12f + .76f * Scatter(81)) * CellSize;
            var z = (iz + .12f + .76f * Scatter(143)) * CellSize;
            if (x < minX || x >= region.X + region.Extent || z < minZ || z >= region.Z + region.Extent) continue;
            if (!terrain.Endless && Math.Max(Math.Abs(x), Math.Abs(z)) > region.Extent * .86f) continue;
            var sample = chunk.SurfaceAt(x, z);
            if (terrain.ShowWater && sample.Altitude <= terrain.WaterLevel + .017f) continue;
            var patch = TerrainGeometry.Noise(x * 1.17 + 29, z * 1.17 - 5, terrain.Seed + 153);
            var meadow = sample.Altitude > ground.SandAltitude - .07f && sample.Altitude < ground.GrassAltitude + .20f;
            var frozen = ground.SnowEnabled && sample.Altitude > ground.SnowAltitude + ground.SnowBlend * .6f;
            var center = new Vector3(x, sample.Height - .003f, z);
            if (trees < TreeLimit && meadow && !frozen && sample.Slope < .56f &&
                Scatter(275) < foliage.TreeDensity * (.06f + .34f * patch * patch))
            {
                trees++;
                var size = (.19f + .20f * Scatter(319)) * foliage.TreeSize;
                var pine = foliage.TreeSpecies == StudioTerrainTreeSpecies.Pine ||
                    (foliage.TreeSpecies == StudioTerrainTreeSpecies.Mixed && Scatter(419) < .34f + .39f * sample.Altitude);
                if (detailed) mesh.ContactShade(chunk, center, size * .24f, .29f);
                mesh.Tree(center, size, pine, Scatter(587) * MathF.Tau, Shade(grass, .81f + .30f * Scatter(771)), Shade(soil, .69f), detailed);
            }
            if (rocks < RockLimit && Scatter(824) < foliage.RockDensity * (.08f + .54f * Math.Max(sample.Slope, .39f * patch)))
            {
                rocks++;
                var size = (.036f + .073f * Scatter(414)) * foliage.RockSize;
                mesh.Stone(center, size, Scatter(665) * MathF.Tau, Scatter(241), Shade(rock, .63f + Scatter(702) * .43f));
            }
            if (tufts < GrassLimit && meadow && !frozen && sample.Slope < .65f &&
                Scatter(292) < foliage.GrassCoverage * (.15f + .71f * patch))
            {
                tufts++;
                var size = (.019f + .031f * Scatter(391)) * foliage.GrassHeight;
                mesh.Tuft(center, size, Scatter(749) * MathF.Tau, Shade(grass, .78f + Scatter(313) * .31f), detailed);
            }
        }
        return (mesh.Vertices.ToArray(), mesh.Indices.ToArray());
    }

    private static Vector4 Shade(Vector4 color, float amount) => new(color.X * amount, color.Y * amount, color.Z * amount, 1);

    private sealed class Mesh
    {
        internal readonly List<SceneVertex> Vertices = new();
        internal readonly List<int> Indices = new();

        internal void Tree(Vector3 center, float height, bool pine, float angle, Vector4 leaves, Vector4 bark, bool detailed)
        {
            var lean = Direction(angle) * .095f * height;
            if (detailed)
            {
                DetailedTree(center, height, pine, angle, leaves, bark, lean);
                return;
            }
            Crown(center, center + new Vector3(lean.X, height * .81f, lean.Z), height * .048f, 5, angle, bark, bark);
            if (pine)
            {
                for (var tier = 0; tier < 4; tier++)
                {
                    var y = height * (.28f + .145f * tier);
                    var branch = center + Vector3.UnitY * y + lean * (y / height);
                    var tip = branch + Vector3.UnitY * (height * (.35f - .018f * tier));
                    var radius = height * (.25f - tier * .041f);
                    Crown(branch, tip, radius, 7, angle + tier * .73f, Shade(leaves, .78f + tier * .07f), Shade(leaves, .52f));
                }
            }
            else
            {
                var crown = center + Vector3.UnitY * (height * .68f) + lean;
                for (var branch = 0; branch < 5; branch++)
                {
                    var direction = Direction(angle + branch * 2.40f);
                    var clump = crown + direction * (.085f + (branch % 2) * .029f) * height + Vector3.UnitY * (branch % 3) * height * .068f;
                    Lobe(clump, new Vector3(height * .185f, height * .16f, height * .16f), angle + branch * .41f, Shade(leaves, .78f + branch * .06f));
                }
            }
        }

        private void DetailedTree(Vector3 center, float height, bool pine, float angle, Vector4 leaves, Vector4 bark, Vector3 lean)
        {
            var joint = center + Vector3.UnitY * (height * .46f) + lean * .58f;
            var top = center + Vector3.UnitY * (height * (pine ? .97f : .83f)) + lean;
            Tube(center, joint, height * .028f, height * .019f, 7, angle, bark);
            Tube(joint, top, height * .019f, height * .004f, 6, angle + .13f, bark);
            if (pine)
            {
                for (var tier = 0; tier < 5; tier++)
                {
                    var baseHeight = .31f + tier * .125f;
                    var ring = center + Vector3.UnitY * (baseHeight * height) + lean * baseHeight;
                    var reach = (.252f - tier * .034f) * height;
                    var core = ring + Direction(angle + tier * 2.4f) * (reach * .17f) + Vector3.UnitY * (reach * .13f);
                    SmoothLobe(core, new Vector3(reach * .73f, reach * .47f, reach * .63f), angle + tier * .77f,
                        Shade(leaves, .74f + tier * .052f));
                    for (var branch = 0; branch < 4; branch++)
                    {
                        var rotation = angle + tier * .72f + branch * MathF.PI / 2;
                        var direction = Direction(rotation);
                        var variation = .86f + .16f * MathF.Sin(rotation * 2.81f);
                        var tip = ring + direction * (reach * variation) + Vector3.UnitY * (height * (.025f + .022f * variation));
                        Tube(ring, tip, height * .009f * (1f - .085f * tier), height * .0019f, 3, rotation, bark);
                        var green = Shade(leaves, .72f + tier * .057f + variation * .12f);
                        ConiferNeedles(Vector3.Lerp(ring, tip, .20f), tip, reach, rotation, green);
                    }
                }
                SmoothLobe(top - Vector3.UnitY * (.074f * height), new Vector3(.052f, .117f, .057f) * height, angle, Shade(leaves, 1.02f));
            }
            else
            {
                for (var branch = 0; branch < 6; branch++)
                {
                    var rotation = angle + branch * 2.40f;
                    var direction = Direction(rotation);
                    var variation = .5f + .5f * MathF.Cos(rotation * 3.11f);
                    var root = Vector3.Lerp(joint, top, .14f + .40f * variation);
                    var elbow = root + direction * (height * (.085f + .04f * variation)) + Vector3.UnitY * (height * .088f);
                    var tip = elbow + direction * (height * (.065f + .029f * variation)) + Vector3.UnitY * (height * .036f);
                    Tube(root, elbow, height * .012f, height * .007f, 4, rotation, bark);
                    Tube(elbow, tip, height * .007f, height * .002f, 3, rotation + .18f, bark);
                    var neighbor = elbow + Direction(rotation + .68f) * (height * .095f) + Vector3.UnitY * (height * .058f);
                    Tube(elbow, neighbor, height * .006f, height * .0019f, 3, rotation - .23f, bark);
                    var green = Shade(leaves, .80f + .29f * variation);
                    SmoothLobe(tip, new Vector3(.115f, .113f, .092f) * height, rotation, green);
                    SmoothLobe(neighbor, new Vector3(.085f, .090f, .094f) * height, rotation + .71f, Shade(green, 1.13f));
                }
                SmoothLobe(top + Vector3.UnitY * (height * .068f), new Vector3(.14f, .10f, .12f) * height, angle, Shade(leaves, 1.08f));
            }
        }

        private void ConiferNeedles(Vector3 start, Vector3 tip, float reach, float angle, Vector4 green)
        {
            var lateral = Direction(angle + MathF.PI / 2);
            var mid = Vector3.Lerp(start, tip, .46f);
            var up = Vector3.UnitY * (reach * .22f);
            var width = reach * .42f;
            var left = mid - lateral * width;
            var right = mid + lateral * width;
            Face(start, mid + up, left, Shade(green, .78f), Shine(green, .10f));
            Face(left, mid + up, tip, green, Shine(green, .11f));
            Face(tip, mid + up, right, Shade(green, .91f), Shine(green, .08f));
            Face(right, mid + up, start, Shade(green, .86f), green);
            for (var strip = 0; strip < 3; strip++)
            {
                var stem = Vector3.Lerp(start, tip, .29f + strip * .19f) + Vector3.UnitY * (reach * .05f);
                var tuft = (strip % 2 == 0 ? lateral : -lateral) * (width * (.62f - strip * .12f));
                Face(stem - up * .25f, stem + tuft + up * .17f, tip, Shade(green, .88f), Shine(green, .16f));
            }
        }

        internal void ContactShade(TerrainGeometry terrain, Vector3 basePoint, float radius, float alpha)
        {
            var center = basePoint + new Vector3(radius * .27f, 0, -radius * .15f);
            center.Y = terrain.SurfaceY(center.X, center.Z, includeWater: false) + .0035f;
            var core = new Vector4(.025f, .028f, .02f, alpha);
            var edge = core with { W = 0 };
            for (var side = 0; side < 8; side++)
            {
                var a = Edge(side);
                var b = Edge(side + 1);
                var index = Vertices.Count;
                Vertices.Add(new SceneVertex(a, Vector3.UnitY, Vector2.Zero, edge));
                Vertices.Add(new SceneVertex(center, Vector3.UnitY, Vector2.Zero, core));
                Vertices.Add(new SceneVertex(b, Vector3.UnitY, Vector2.Zero, edge));
                Indices.Add(index);
                Indices.Add(index + 1);
                Indices.Add(index + 2);
            }

            Vector3 Edge(int side)
            {
                var v = center + Direction(side * MathF.Tau / 8) * new Vector3(radius * 1.34f, 0, radius * 1.03f);
                v.Y = terrain.SurfaceY(v.X, v.Z, includeWater: false) + .003f;
                return v;
            }
        }

        private void Tube(Vector3 start, Vector3 end, float startRadius, float endRadius, int sides, float angle, Vector4 material)
        {
            var axis = Vector3.Normalize(end - start);
            var cross = Vector3.Normalize(Vector3.Cross(axis, Math.Abs(axis.Y) > .9f ? Vector3.UnitX : Vector3.UnitY));
            var other = Vector3.Cross(axis, cross);
            for (var side = 0; side < sides; side++)
            {
                var a = angle + side * MathF.Tau / sides;
                var b = angle + (side + 1) * MathF.Tau / sides;
                var left = cross * MathF.Cos(a) + other * MathF.Sin(a);
                var right = cross * MathF.Cos(b) + other * MathF.Sin(b);
                var baseLeft = start + left * startRadius;
                var baseRight = start + right * startRadius;
                var tipLeft = end + left * endRadius;
                var tipRight = end + right * endRadius;
                var color = Shade(material, .81f + .17f * (side % 3) / 2);
                SmoothFace(baseLeft, tipLeft, baseRight, left, left, right, color);
                SmoothFace(baseRight, tipLeft, tipRight, right, left, right, color);
            }
        }

        private void SmoothLobe(Vector3 center, Vector3 radius, float angle, Vector4 color)
        {
            const int sides = 7;
            for (var side = 0; side < sides; side++)
            {
                var a = Rim(side, .26f);
                var b = Rim(side + 1, .26f);
                var c = Rim(side, -.39f);
                var d = Rim(side + 1, -.39f);
                var upper = center + new Vector3(radius.X * .14f, radius.Y, radius.Z * .09f);
                var lower = center - Vector3.UnitY * (radius.Y * .83f);
                var tint = Shade(color, .88f + .14f * MathF.Sin(side * 2.32f + angle));
                Blend(a, upper, b, Shine(tint, .10f));
                Blend(a, b, c, tint);
                Blend(c, b, d, Shade(tint, .91f));
                Blend(d, lower, c, Shade(tint, .73f));
            }

            Vector3 Rim(int side, float level)
            {
                side %= sides;
                var direction = Direction(angle + side * MathF.Tau / sides + .17f * MathF.Sin(side * 1.67f + angle));
                var width = .77f + .20f * MathF.Cos(angle * 1.28f + side * 2.11f + level * 2.31f);
                var height = level + .13f * MathF.Sin(side * 2.17f + angle);
                return center + direction * radius * width + Vector3.UnitY * (height * radius.Y);
            }

            void Blend(Vector3 a, Vector3 b, Vector3 c, Vector4 tint) => SmoothFace(a, b, c,
                Vector3.Normalize((a - center) / radius), Vector3.Normalize((b - center) / radius), Vector3.Normalize((c - center) / radius), tint);
        }

        internal void Stone(Vector3 center, float size, float angle, float shape, Vector4 color)
        {
            var radii = new Vector3(size * (.76f + shape * .61f), size * (.54f + shape * .30f), size * (1.04f - shape * .31f));
            var crest = center + new Vector3(radii.X * .18f, radii.Y * .91f, -radii.Z * .15f);
            for (var side = 0; side < 6; side++)
            {
                var next = (side + 1) % 6;
                var a = Rim(side, false);
                var b = Rim(next, false);
                var c = Rim(side, true);
                var d = Rim(next, true);
                var tone = Shade(color, .74f + .16f * (side % 3));
                Face(a, c, b, Shade(tone, .72f), color);
                Face(b, c, d, tone, color);
                Face(c, crest, d, tone, Shine(color, .13f));
            }

            Vector3 Rim(int side, bool upper)
            {
                var direction = Direction(angle + (.06f * (side % 2) + side) * MathF.Tau / 6);
                var ratio = (upper ? .64f : 1) * (.86f + .12f * MathF.Sin(side * 2 + shape * 8));
                var height = upper ? radii.Y * (.53f + .22f * MathF.Sin(side + shape * 7)) : -.009f;
                return center + direction * radii * ratio + Vector3.UnitY * height;
            }
        }

        internal void Tuft(Vector3 root, float size, float angle, Vector4 color, bool detailed)
        {
            for (var blade = 0; blade < (detailed ? 8 : 5); blade++)
            {
                var dir = Direction(angle + blade * 2.40f);
                var span = Vector3.Cross(dir, Vector3.UnitY) * (size * (.066f + blade * .011f));
                var tip = root + Vector3.UnitY * (size * (.62f + blade * .09f)) + dir * size * (.28f + blade * .03f);
                if (detailed)
                {
                    var joint = Vector3.Lerp(root, tip, .63f) - dir * size * .09f;
                    var left = joint - span * .57f;
                    var right = joint + span * .57f;
                    Face(root - span, left, root + span, Shade(color, .64f), Shade(color, .88f));
                    Face(root + span, left, right, Shade(color, .73f), color);
                    Face(left, tip, right, color, Shine(color, .22f));
                }
                else Face(root - span, root + span, tip, Shade(color, .78f), Shine(color, .17f));
            }
        }

        private void SmoothFace(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Vector4 color)
        {
            var index = Vertices.Count;
            Vertices.Add(new SceneVertex(a, na, Vector2.Zero, color));
            Vertices.Add(new SceneVertex(b, nb, Vector2.Zero, color));
            Vertices.Add(new SceneVertex(c, nc, Vector2.Zero, color));
            Indices.Add(index);
            Indices.Add(index + 1);
            Indices.Add(index + 2);
        }

        private void Crown(Vector3 center, Vector3 top, float radius, int sides, float angle, Vector4 color, Vector4 bottomColor)
        {
            for (var side = 0; side < sides; side++)
            {
                var first = center + Direction(angle + side * MathF.Tau / sides) * radius;
                var second = center + Direction(angle + (side + 1) * MathF.Tau / sides) * radius;
                Face(first, top, second, Shade(color, .83f + .12f * (side % 3)), Shine(color, .12f));
                Face(second, center - Vector3.UnitY * (radius * .16f), first, bottomColor, bottomColor);
            }
        }

        private void Lobe(Vector3 center, Vector3 radius, float angle, Vector4 color)
        {
            const int sides = 6;
            for (var side = 0; side < sides; side++)
            {
                var first = Ring(side);
                var second = Ring((side + 1) % sides);
                var top = center + new Vector3(radius.X * .15f, radius.Y, -radius.Z * .11f);
                var bottom = center - Vector3.UnitY * (radius.Y * .71f);
                var shade = Shade(color, .84f + .09f * (side % 3));
                Face(first, top, second, shade, Shine(shade, .09f));
                Face(second, bottom, first, Shade(shade, .68f), shade);
            }

            Vector3 Ring(int side) => center + Direction(angle + side * MathF.Tau / sides) * radius * (.89f + .11f * (side % 3));
        }

        private void Face(Vector3 a, Vector3 b, Vector3 c, Vector4 lower, Vector4 upper)
        {
            var cross = Vector3.Cross(b - a, c - a);
            if (cross.LengthSquared() < 1e-12f) return;
            var normal = Vector3.Normalize(cross);
            var index = Vertices.Count;
            Vertices.Add(new SceneVertex(a, normal, Vector2.Zero, lower));
            Vertices.Add(new SceneVertex(b, normal, Vector2.Zero, upper));
            Vertices.Add(new SceneVertex(c, normal, Vector2.Zero, lower));
            Indices.Add(index);
            Indices.Add(index + 1);
            Indices.Add(index + 2);
        }

        private static Vector3 Direction(float angle) => new(MathF.Cos(angle), 0, MathF.Sin(angle));
        private static Vector4 Shine(Vector4 color, float strength) => Vector4.Lerp(color, new Vector4(.88f, .85f, .68f, 1), strength);
    }
}
