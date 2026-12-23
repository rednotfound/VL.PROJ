using System;
using System.Linq;
using GeographicLib;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using Xunit;

namespace VL.PROJ.Tests;

// Distance, Length, Area and Densify (Geodesic), 2026-12-23 (written in VL.NetTopologySuite on a
// branch, moved here with the nodes the same day). Every expected number comes from a
// published source, cited beside it, never from the code under test:
//
// [PY]  GeographicLib's Python examples, https://geographiclib.sourceforge.io/Python/doc/examples.html
//       (read 2026-12-23): Wellington-Salamanca 19959679.267 m; Antarctica's perimeter
//       16831067.893 m and area 13662703680020.1 m^2; Beijing-San Francisco waypoints.
// [GS]  GeodSolve(1)'s EXAMPLES, https://geographiclib.sourceforge.io/C++/doc/GeodSolve.1.html:
//       JFK to Singapore Changi 15347628 m (printed to the metre, -p 0), its waypoint 5/10 at
//       70:20:29.2N 097:01:29.4E.
// [CF]  The closed form for the area of a latitude/longitude cell on an ellipsoid (the authalic
//       integral, Snyder, Map Projections - A Working Manual, eq. 3-12), computed in the test.
public class GeodesicTests
{
    static readonly WKTReader Reader = new();
    static Geometry G(string wkt) => Reader.Read(wkt);
    static Coordinate LonLat(double lon, double lat) => new(lon, lat);

    static double Dms(int d, int m, double s) => d + m / 60.0 + s / 3600.0;

    // ── Distance (Geodesic) ──────────────────────────────────────────────────

    [Fact]
    public void Distance_is_GeographicLibs_Wellington_to_Salamanca()
    {
        // [PY] geod.Inverse(-41.32, 174.81, 40.96, -5.50) -> "The distance is 19959679.267 m."
        var d = GeodesicNodes.DistanceGeodesic(LonLat(174.81, -41.32), LonLat(-5.50, 40.96));
        Assert.Equal(19959679.267, d, 0.001);
    }

    [Fact]
    public void Distance_is_GeodSolves_JFK_to_Singapore()
    {
        // [GS] 40:38:23N 073:46:44W -> 01:21:33N 103:59:22E: 15347628 (rounded to the metre)
        var jfk = LonLat(-Dms(73, 46, 44), Dms(40, 38, 23));
        var sin = LonLat(Dms(103, 59, 22), Dms(1, 21, 33));
        Assert.Equal(15347628, GeodesicNodes.DistanceGeodesic(jfk, sin), 0.5);
        Assert.Equal(15347628, GeodesicNodes.DistanceGeodesic(sin, jfk), 0.5);
    }

    [Fact]
    public void Distance_with_no_answer_is_NaN_and_never_throws()
    {
        Assert.True(double.IsNaN(GeodesicNodes.DistanceGeodesic(null, LonLat(0, 0))));
        Assert.True(double.IsNaN(GeodesicNodes.DistanceGeodesic(LonLat(0, 0), null)));
        Assert.True(double.IsNaN(GeodesicNodes.DistanceGeodesic(LonLat(double.NaN, 0), LonLat(0, 0))));
        Assert.True(double.IsNaN(GeodesicNodes.DistanceGeodesic(LonLat(0, 95), LonLat(0, 0))));
        Assert.True(double.IsNaN(GeodesicNodes.DistanceGeodesic(LonLat(1e300, 1e300), LonLat(0, 0))));
        Assert.Equal(0, GeodesicNodes.DistanceGeodesic(LonLat(5, 50), LonLat(5, 50)));
    }

    // ── Length (Geodesic) ────────────────────────────────────────────────────

    // [PY] Antarctica, (lat, lon) as the page lists them; WKT takes lon lat, closed.
    static readonly (double Lat, double Lon)[] Antarctica =
    {
        (-63.1, -58), (-72.9, -74), (-71.9, -102), (-74.9, -102), (-74.3, -131),
        (-77.5, -163), (-77.4, 163), (-71.7, 172), (-65.9, 140), (-65.7, 113),
        (-66.6, 88), (-66.9, 59), (-69.8, 25), (-70.0, -4), (-71.0, -14),
        (-77.3, -33), (-77.9, -46), (-74.7, -61),
    };

    static Polygon AntarcticaPolygon(bool reversed = false)
    {
        var ring = Antarctica.Select(p => new Coordinate(p.Lon, p.Lat)).ToList();
        if (reversed) ring.Reverse();
        ring.Add(ring[0].Copy());
        return new GeometryFactory().CreatePolygon(ring.ToArray());
    }

    [Fact]
    public void Length_of_a_polygon_is_GeographicLibs_Antarctica_perimeter()
    {
        // [PY] "Perimeter/area of Antarctica are 16831067.893 m / 13662703680020.1 m^2"
        Assert.Equal(16831067.893, GeodesicNodes.LengthGeodesic(AntarcticaPolygon()), 0.001);
    }

    [Fact]
    public void Length_sums_the_segments_of_every_line_and_ring()
    {
        // There and back again: each segment is [PY]'s Wellington-Salamanca.
        var line = G("LINESTRING (174.81 -41.32, -5.5 40.96, 174.81 -41.32)");
        Assert.Equal(2 * 19959679.267, GeodesicNodes.LengthGeodesic(line), 0.002);

        var multi = G("MULTILINESTRING ((174.81 -41.32, -5.5 40.96), (174.81 -41.32, -5.5 40.96))");
        Assert.Equal(2 * 19959679.267, GeodesicNodes.LengthGeodesic(multi), 0.002);

        // A hole's ring counts, as in the planar Length.
        var withHole = G("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0), (4 4, 6 4, 6 6, 4 6, 4 4))");
        var shell = G("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0))");
        var hole = G("LINESTRING (4 4, 6 4, 6 6, 4 6, 4 4)");
        Assert.Equal(GeodesicNodes.LengthGeodesic(shell) + GeodesicNodes.LengthGeodesic(hole),
            GeodesicNodes.LengthGeodesic(withHole), 1e-6);
    }

    [Fact]
    public void Length_of_nothing_and_of_points_is_zero()
    {
        Assert.Equal(0, GeodesicNodes.LengthGeodesic(null));
        Assert.Equal(0, GeodesicNodes.LengthGeodesic(G("LINESTRING EMPTY")));
        Assert.Equal(0, GeodesicNodes.LengthGeodesic(G("POINT (1 2)")));
        Assert.Equal(0, GeodesicNodes.LengthGeodesic(G("MULTIPOINT ((1 2), (3 4))")));
    }

    // ── Area (Geodesic) ──────────────────────────────────────────────────────

    [Fact]
    public void Area_is_GeographicLibs_Antarctica_either_way_round()
    {
        // [PY] 13662703680020.1 m^2. The page's points run clockwise seen from above the south
        // pole's other side, i.e. its sign is GeographicLib's; reversed must give the same.
        Assert.Equal(13662703680020.1, GeodesicNodes.AreaGeodesic(AntarcticaPolygon()), 0.5);
        Assert.Equal(13662703680020.1, GeodesicNodes.AreaGeodesic(AntarcticaPolygon(reversed: true)), 0.5);
    }

    // [CF] A cell between latitudes p1..p2 and a longitude span dl on the WGS84 ellipsoid:
    // A = b^2 dl / 2 (q(p2) - q(p1)), q(p) = sin p / (1 - e^2 sin^2 p) + ln((1 + e sin p) / (1 - e sin p)) / (2e).
    // Its north edge is a PARALLEL; the geodesic polygon's north edge is a geodesic, which bulges
    // poleward by about 4 m at 1 degree north, adding ~3e5 m^2 (2.5e-5 of the cell). So the
    // geodesic area is a little larger than the cell, and within 1e-4 of it.
    static double CellArea(double lat1, double lat2, double dlonDeg)
    {
        const double a = 6378137.0, f = 1 / 298.257223563;
        double b = a * (1 - f), e2 = f * (2 - f), e = Math.Sqrt(e2);
        double Q(double deg)
        {
            var s = Math.Sin(deg * Math.PI / 180);
            return s / (1 - e2 * s * s) + Math.Log((1 + e * s) / (1 - e * s)) / (2 * e);
        }
        return b * b * (dlonDeg * Math.PI / 180) / 2 * (Q(lat2) - Q(lat1));
    }

    [Fact]
    public void Area_of_a_degree_cell_at_the_equator_is_the_ellipsoids_closed_form()
    {
        var cell = CellArea(0, 1, 1); // 12,308,463,894 m^2
        var area = GeodesicNodes.AreaGeodesic(G("POLYGON ((0 0, 1 0, 1 1, 0 1, 0 0))"));
        Assert.InRange(area, cell, cell * (1 + 1e-4));
        Assert.Equal(area, GeodesicNodes.AreaGeodesic(G("POLYGON ((0 0, 0 1, 1 1, 1 0, 0 0))")), 1e-3);
    }

    [Fact]
    public void Area_subtracts_holes_and_sums_parts()
    {
        var shell = GeodesicNodes.AreaGeodesic(G("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0))"));
        var hole = GeodesicNodes.AreaGeodesic(G("POLYGON ((4 4, 6 4, 6 6, 4 6, 4 4))"));
        var withHole = GeodesicNodes.AreaGeodesic(G("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0), (4 4, 6 4, 6 6, 4 6, 4 4))"));
        Assert.Equal(shell - hole, withHole, 1e-3);
        Assert.True(hole > 0 && withHole < shell);

        var two = GeodesicNodes.AreaGeodesic(G("MULTIPOLYGON (((0 0, 10 0, 10 10, 0 10, 0 0)), ((20 0, 30 0, 30 10, 20 10, 20 0)))"));
        Assert.Equal(2 * shell, two, 1e-3); // the same cell, moved 20 degrees east along the equator
    }

    [Fact]
    public void Area_of_nothing_points_and_lines_is_zero()
    {
        Assert.Equal(0, GeodesicNodes.AreaGeodesic(null));
        Assert.Equal(0, GeodesicNodes.AreaGeodesic(G("POLYGON EMPTY")));
        Assert.Equal(0, GeodesicNodes.AreaGeodesic(G("POINT (1 2)")));
        Assert.Equal(0, GeodesicNodes.AreaGeodesic(G("LINESTRING (0 0, 1 1)")));
    }

    // ── Densify (Geodesic) ───────────────────────────────────────────────────

    static readonly Geometry LondonNewYork = G("LINESTRING (-0.1278 51.5074, -74.006 40.7128)");

    // GeographicLib's own Inverse, not the node's code path: the check of a segment's length.
    static double Inverse(Coordinate a, Coordinate b)
    {
        Geodesic.WGS84.Inverse(a.Y, a.X, b.Y, b.X, out double s12);
        return s12;
    }

    [Fact]
    public void Densify_keeps_every_segment_within_the_spacing_and_the_endpoints()
    {
        const double spacing = 100_000;
        var result = GeodesicNodes.DensifyGeodesic(LondonNewYork, spacing);
        var c = result.Coordinates;
        Assert.True(c.Length > 50, $"{c.Length} points");
        Assert.Equal(-0.1278, c[0].X); Assert.Equal(51.5074, c[0].Y);
        Assert.Equal(-74.006, c[^1].X); Assert.Equal(40.7128, c[^1].Y);
        for (int i = 1; i < c.Length; i++)
            Assert.True(Inverse(c[i - 1], c[i]) <= spacing + 1e-6, $"segment {i}: {Inverse(c[i - 1], c[i])} m");
        // Equal pieces, as few as keep to the spacing: ceil(5,585 km / 100 km) of them.
        var total = Inverse(c[0], c[^1]);
        Assert.Equal((int)Math.Ceiling(total / spacing) + 1, c.Length);
    }

    [Fact]
    public void Densify_London_New_York_bends_north_of_the_straight_line()
    {
        var c = GeodesicNodes.DensifyGeodesic(LondonNewYork, 50_000).Coordinates;
        // The point nearest the straight line's middle longitude, -37.07: the straight lon/lat line
        // is at 46.11 there; a flight path passes over the sea south of Greenland, around 52.
        var mid = c.OrderBy(p => Math.Abs(p.X - (-0.1278 - 74.006) / 2)).First();
        Assert.True(mid.Y > 51, $"midpoint at {mid.Y}");
    }

    [Fact]
    public void Densify_passes_GeodSolves_JFK_Singapore_waypoint()
    {
        // [GS] waypoint 5/10 of JFK -> Changi: 70:20:29.2N 097:01:29.4E. With ten equal pieces
        // (spacing a tenth of the distance plus a metre), point 5 is that waypoint.
        var jfk = new Coordinate(-Dms(73, 46, 44), Dms(40, 38, 23));
        var sin = new Coordinate(Dms(103, 59, 22), Dms(1, 21, 33));
        var line = new GeometryFactory().CreateLineString(new[] { jfk, sin });
        var c = GeodesicNodes.DensifyGeodesic(line, 15347628 / 10.0 + 1).Coordinates;
        Assert.Equal(11, c.Length);
        Assert.Equal(Dms(70, 20, 29.2), c[5].Y, 0.0001); // 0.1" = 3e-5 degrees, the printed precision
        Assert.Equal(Dms(97, 1, 29.4), c[5].X, 0.0001);
    }

    [Fact]
    public void Densify_keeps_a_polygon_closed_with_its_hole_and_SRID()
    {
        var polygon = G("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0), (4 4, 6 4, 6 6, 4 6, 4 4))");
        polygon.SRID = 4326;
        var result = (Polygon)GeodesicNodes.DensifyGeodesic(polygon, 50_000);
        Assert.Equal(4326, result.SRID);
        Assert.Equal(1, result.NumInteriorRings);
        Assert.True(result.ExteriorRing.IsClosed && result.InteriorRings[0].IsClosed);
        Assert.True(result.ExteriorRing.NumPoints > 20);
        // Densifying moves no area: the geodesic polygon is the same polygon.
        Assert.Equal(GeodesicNodes.AreaGeodesic(polygon), GeodesicNodes.AreaGeodesic(result), 1.0);
    }

    [Fact]
    public void Densify_at_zero_changes_nothing_and_never_runs_unbounded()
    {
        Assert.Equal(LondonNewYork, GeodesicNodes.DensifyGeodesic(LondonNewYork, 0));
        Assert.NotSame(LondonNewYork, GeodesicNodes.DensifyGeodesic(LondonNewYork, 0));
        Assert.Equal(LondonNewYork, GeodesicNodes.DensifyGeodesic(LondonNewYork, -5));
        Assert.Equal(LondonNewYork, GeodesicNodes.DensifyGeodesic(LondonNewYork, double.NaN));
        Assert.True(GeodesicNodes.DensifyGeodesic(null, 10).IsEmpty);

        // 1 mm on 5,585 km would be 5.6 billion points; the spacing is raised to keep 100,000.
        var tiny = GeodesicNodes.DensifyGeodesic(LondonNewYork, 0.001);
        Assert.InRange(tiny.NumPoints, 99_000, GeodesicNodes.MaxVertices + 2);

        // A vertex that is no position leaves its segments as they are, the rest densified.
        var bad = G("LINESTRING (0 0, 0 1e300, 1 0, 2 0)");
        var r = GeodesicNodes.DensifyGeodesic(bad, 10_000);
        Assert.True(r.NumPoints > 4 && r.NumPoints < 30, $"{r.NumPoints}");
    }

    [Fact]
    public void Densify_interpolates_Z_and_copies_the_coordinates()
    {
        var line = G("LINESTRING Z (0 0 0, 1 0 100)");
        var c = GeodesicNodes.DensifyGeodesic(line, 20_000).Coordinates;
        Assert.Equal(7, c.Length); // 111.3 km in 6 pieces of 18.6 km
        Assert.Equal(50, c[3].Z, 1e-9);
        Assert.NotSame(line.Coordinates[0], c[0]);
    }

    // ── Densify (Geodesic) at the antimeridian ───────────────────────────────

    static LineString[] Parts(Geometry g) => g switch
    {
        LineString line => [line],
        _ => ((MultiLineString)g).Geometries.Cast<LineString>().ToArray(),
    };

    // What holds for every cut: longitudes in range, no jump within a part, and each part starts where
    // the one before it ended, on the other side.
    static LineString[] CheckedParts(string wkt, double spacing)
    {
        var input = G(wkt);
        input.SRID = 4326;
        var result = GeodesicNodes.DensifyGeodesic(input, spacing);
        Assert.Equal(4326, result.SRID);
        var parts = Parts(result);
        foreach (var part in parts)
        {
            var c = part.Coordinates;
            Assert.True(c.Length >= 2);
            Assert.All(c, p => Assert.InRange(p.X, -180, 180));
            for (int i = 1; i < c.Length; i++) Assert.True(Math.Abs(c[i].X - c[i - 1].X) <= 180, $"{c[i - 1]} -> {c[i]}");
        }
        Assert.Equal(GeodesicNodes.LengthGeodesic(input), GeodesicNodes.LengthGeodesic(result), 1.0);
        return parts;
    }

    [Theory]
    [InlineData(100_000)]
    [InlineData(1e9)]   // no point to add, still cut
    public void Densify_cuts_Tokyo_San_Francisco_at_the_antimeridian(double spacing)
    {
        var parts = CheckedParts("LINESTRING (139.78 35.55, -122.38 37.62)", spacing);
        Assert.Equal(2, parts.Length);
        var (end, start) = (parts[0].EndPoint.Coordinate, parts[1].StartPoint.Coordinate);
        Assert.Equal((180.0, -180.0), (end.X, start.X));
        Assert.Equal(end.Y, start.Y);
        Assert.Equal(new Coordinate(139.78, 35.55), parts[0].StartPoint.Coordinate);
        Assert.Equal(new Coordinate(-122.38, 37.62), parts[1].EndPoint.Coordinate);
        // On the geodesic, not on the straight line between the ends (36.4 there): the two distances add up.
        Assert.True(end.Y > 45, $"cut at {end.Y}");
    }

    [Fact]
    public void Densify_cuts_westwards_too_and_there_and_back_in_three()
    {
        var west = CheckedParts("LINESTRING (-122.38 37.62, 139.78 35.55)", 100_000);
        Assert.Equal((-180.0, 180.0), (west[0].EndPoint.X, west[1].StartPoint.X));
        Assert.Equal(3, CheckedParts("LINESTRING (179 0, -179 1, 179 2)", 50_000).Length);
        // Fiji written past 180, as some data has it.
        Assert.Equal(2, CheckedParts("LINESTRING (178 -17, 182 -17)", 50_000).Length);
    }

    [Theory]
    [InlineData("LINESTRING (-0.1278 51.5074, -74.006 40.7128)", 1)]
    [InlineData("LINESTRING (180 0, 180 10)", 1)]               // along it
    [InlineData("LINESTRING (180 0, -180 10)", 1)]              // the same meridian, two names
    [InlineData("LINESTRING (170 0, 180 5)", 1)]                // up to it
    [InlineData("LINESTRING (170 0, -180 5)", 1)]
    [InlineData("LINESTRING (180 0, -170 5)", 1)]               // away from it
    [InlineData("LINESTRING (170 0, 180 5, 170 10)", 1)]        // touches it and returns
    [InlineData("LINESTRING (170 0, 180 5, -170 10)", 2)]       // crosses it at a vertex
    [InlineData("LINESTRING (170 0, -180 5, -180 10, -170 15)", 2)]
    [InlineData("LINESTRING (170 80, -10 80)", 1)]              // over the pole
    [InlineData("LINESTRING (0 0, 180 0)", 1)]                  // antipodes, over the pole as well
    [InlineData("LINESTRING (180 5, 180 5)", 1)]
    public void Densify_at_180_itself_leaves_no_stub(string wkt, int parts)
    {
        Assert.Equal(parts, CheckedParts(wkt, 100_000).Length);
        Assert.Equal(parts, CheckedParts(wkt, 1e9).Length);
    }

    [Fact]
    public void Densify_cuts_lines_in_collections_interpolates_Z_and_leaves_polygons()
    {
        var multi = (MultiLineString)GeodesicNodes.DensifyGeodesic(G("MULTILINESTRING ((0 0, 1 0), (179 0, -179 0))"), 50_000);
        Assert.Equal(3, multi.NumGeometries);

        var mixed = GeodesicNodes.DensifyGeodesic(G("GEOMETRYCOLLECTION (POINT (1 1), LINESTRING (179 0, -179 0))"), 50_000);
        Assert.IsType<global::NetTopologySuite.Geometries.Point>(mixed.GetGeometryN(0));
        Assert.IsType<MultiLineString>(mixed.GetGeometryN(1));

        var z = Parts(GeodesicNodes.DensifyGeodesic(G("LINESTRING Z (179 0 0, -179 0 100)"), 1e9));
        Assert.Equal(50, z[0].EndPoint.Coordinate.Z, 1e-6);
        Assert.Equal(50, z[1].StartPoint.Coordinate.Z, 1e-6);

        Assert.IsType<Polygon>(GeodesicNodes.DensifyGeodesic(G("POLYGON ((179 0, -179 0, -179 1, 179 1, 179 0))"), 50_000));
        Assert.IsType<LineString>(GeodesicNodes.DensifyGeodesic(G("LINESTRING (179 0, -179 0)"), 0));   // 0 changes nothing
    }

    // ── Every node, every awkward geometry: never throws, never null, never slow ──
    // VL.NetTopologySuite's RobustnessTests corpus (2026-12-12), held here for these four nodes;
    // VL.PROJ has no reflection-wide robustness test of its own.

    static readonly GeometryFactory F = new();

    static (string Name, Geometry? Geometry)[] Corpus() => new (string, Geometry?)[]
    {
        ("null", null),
        ("empty point", G("POINT EMPTY")),
        ("empty line", G("LINESTRING EMPTY")),
        ("empty polygon", G("POLYGON EMPTY")),
        ("empty collection", G("GEOMETRYCOLLECTION EMPTY")),
        ("bowtie", G("POLYGON ((0 0, 4 4, 4 0, 0 4, 0 0))")),
        ("flat polygon", G("POLYGON ((0 0, 1 1, 2 2, 0 0))")),
        ("repeated points", G("LINESTRING (1 1, 1 1, 1 1)")),
        ("mixed collection", G("GEOMETRYCOLLECTION (POINT (1 1), LINESTRING (0 0, 3 3), POLYGON ((0 0, 2 0, 2 2, 0 2, 0 0)))")),
        ("polygon with hole", G("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0), (4 4, 6 4, 6 6, 4 6, 4 4))")),
        ("duplicate multipoint", G("MULTIPOINT ((1 1), (1 1), (1 1))")),
        ("NaN point", F.CreatePoint(new Coordinate(double.NaN, double.NaN))),
        ("huge line", G("LINESTRING (-1e300 -1e300, 1e300 1e300)")),
        ("3D line", G("LINESTRING Z (0 0 1, 5 5 2, 10 0 3)")),
        ("pole to pole", G("LINESTRING (0 90, 0 -90, 180 90)")),
        ("antipodes", G("LINESTRING (0 0, 180 0)")),
    };

    [Fact]
    public void Every_geometry_node_never_throws_never_null_never_slow()
    {
        var problems = new System.Collections.Generic.List<string>();
        foreach (var (name, g) in Corpus())
            foreach (var spacing in new[] { 0.0, 1.0, 1e-9, -1.0, double.NaN, double.PositiveInfinity })
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    GeodesicNodes.LengthGeodesic(g);
                    GeodesicNodes.AreaGeodesic(g);
                    if (GeodesicNodes.DensifyGeodesic(g, spacing) is null) problems.Add($"{name} @ {spacing}: Densify null");
                }
                catch (Exception e) { problems.Add($"{name} @ {spacing}: throws {e.GetType().Name}: {e.Message}"); }
                if (sw.ElapsedMilliseconds > 2000) problems.Add($"{name} @ {spacing}: {sw.ElapsedMilliseconds} ms");
            }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    // ── The shape: names, category, pins, as VL imports them ──

    [Fact]
    public void The_nodes_are_PROJ_variants_with_the_planar_siblings_pins()
    {
        var t = typeof(GeodesicNodes);
        Assert.NotNull(System.Reflection.CustomAttributeExtensions.GetCustomAttribute<VL.Core.Import.SkipCategoryAttribute>(t));
        string Shape(string method)
        {
            var m = t.GetMethod(method)!;
            var name = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<VL.Core.Import.NameAttribute>(m)!.Name;
            return name + "(" + string.Join(", ", m.GetParameters().Select(p => p.Name + ":" + p.ParameterType.Name)) + ") -> " + m.ReturnType.Name;
        }
        Assert.Equal("Distance (Geodesic)(a:Coordinate, b:Coordinate) -> Double", Shape(nameof(GeodesicNodes.DistanceGeodesic)));
        Assert.Equal("Length (Geodesic)(geometry:Geometry) -> Double", Shape(nameof(GeodesicNodes.LengthGeodesic)));
        Assert.Equal("Area (Geodesic)(geometry:Geometry) -> Double", Shape(nameof(GeodesicNodes.AreaGeodesic)));
        Assert.Equal("Densify (Geodesic)(geometry:Geometry, spacing:Double) -> Geometry", Shape(nameof(GeodesicNodes.DensifyGeodesic)));
        Assert.Equal(0.0, t.GetMethod(nameof(GeodesicNodes.DensifyGeodesic))!.GetParameters()[1].DefaultValue);
    }
}
