using System;
using System.Collections.Generic;
using System.Linq;
using GeographicLib;
using NetTopologySuite.Geometries;

namespace VL.PROJ;

/// <summary>
/// Geodesics on the WGS84 ellipsoid for the (Geodesic) nodes. Internal: none of this is a node.
/// </summary>
/// <remarks>
/// <para>2026-12-23, the maintainer's choice (VL.Globe's docs/DESIGN-GIS-1.md, sections 2.1 and 3):
/// Karney's algorithm on WGS84, what QGIS, ArcGIS and PROJ measure with, rather than a sphere of
/// 6,371,008.8 m (Turf, OpenLayers), which is up to ~0.5 % off. GeographicLib.NET is a C# port of
/// Karney's GeographicLib; its WGS84 Geodesic is accurate to about 15 nm.</para>
/// <para>Why not PROJ's own geodesic (geodesic.c, Karney's C port of the same library): SharpProj
/// 9.5001.295 exposes only GeoDistance, GeoDistanceZ and GeoArea - no geodesic line and no position
/// along it, which Densify needs. One backend for all four nodes, managed, so it works without
/// touching PROJ's lock or its native load.</para>
/// <para>X is longitude, Y latitude, in degrees. A latitude outside -90..90 or a NaN ordinate gives
/// NaN from GeographicLib (no exception); every caller here turns that into its own "no answer".</para>
/// </remarks>
internal static class Geodesy
{
    internal static Geodesic Earth => Geodesic.WGS84;

    /// <summary>The geodesic distance in metres; NaN when either ordinate is not a position.</summary>
    internal static double Distance(Coordinate a, Coordinate b)
    {
        Earth.Inverse(a.Y, a.X, b.Y, b.X, out double s12);
        return s12;
    }

    /// <summary>Every line of a geometry: a LineString, each ring of a polygon, recursing into collections.</summary>
    internal static IEnumerable<LineString> Lines(Geometry geometry)
    {
        switch (geometry)
        {
            case LineString line:
                yield return line;
                break;
            case Polygon polygon:
                yield return polygon.ExteriorRing;
                foreach (var hole in polygon.InteriorRings) yield return hole;
                break;
            case GeometryCollection collection:
                foreach (var part in collection.Geometries)
                    foreach (var line in Lines(part)) yield return line;
                break;
        }
    }

    /// <summary>The geodesic length of one sequence, segment by segment, in metres.</summary>
    internal static double Length(CoordinateSequence sequence)
    {
        double sum = 0;
        for (int i = 1; i < sequence.Count; i++)
            sum += Distance(sequence.GetCoordinate(i - 1), sequence.GetCoordinate(i));
        return sum;
    }

    // PolygonArea's Compute(reverse: false, sign: true) gives the signed area, counter-clockwise
    // positive. Taken as an absolute value, so a ring wound either way measures the same - NTS
    // does not normalise orientation, and neither GeoJSON's right-hand rule nor WKT's habit is
    // reliable in data from the wild. The closing point of an NTS ring repeats the first, and
    // PolygonArea closes the ring itself, so it is left out (adding it would add a zero edge, which
    // is harmless, but the count would be wrong for a 3-point check).

    /// <summary>The geodesic area enclosed by one ring, in square metres, whichever way it winds.</summary>
    internal static double RingArea(LineString ring)
    {
        var sequence = ring.CoordinateSequence;
        int count = sequence.Count;
        if (count > 1 && sequence.GetCoordinate(0).Equals2D(sequence.GetCoordinate(count - 1))) count--;
        if (count < 3) return 0;

        var polygon = new PolygonArea(Earth, false);
        for (int i = 0; i < count; i++)
            polygon.AddPoint(sequence.GetY(i), sequence.GetX(i));
        return Math.Abs(polygon.Compute(false, true).area);
    }

    /// <summary>The geodesic area of a polygon, holes subtracted; of a collection, its parts summed.</summary>
    internal static double Area(Geometry geometry)
    {
        switch (geometry)
        {
            case Polygon polygon:
                if (polygon.IsEmpty) return 0;
                double area = RingArea(polygon.ExteriorRing);
                foreach (var hole in polygon.InteriorRings) area -= RingArea(hole);
                return area;
            case GeometryCollection collection:
                double sum = 0;
                foreach (var part in collection.Geometries) sum += Area(part);
                return sum;
            default:
                return 0;
        }
    }

    /// <summary>The geodesic length of every line of a geometry, in metres.</summary>
    internal static double Length(Geometry geometry)
    {
        double sum = 0;
        foreach (var line in Lines(geometry)) sum += Length(line.CoordinateSequence);
        return sum;
    }

    // The length Densify (Geodesic) bounds its point count by: segments that are not positions
    // (NaN, a latitude beyond 90) add nothing, so one bad vertex cannot lift the bound.

    /// <summary>The geodesic length of every line of a geometry, segments with no answer left out.</summary>
    internal static double FiniteLength(Geometry geometry)
    {
        double sum = 0;
        foreach (var line in Lines(geometry))
        {
            var sequence = line.CoordinateSequence;
            for (int i = 1; i < sequence.Count; i++)
            {
                double s = Distance(sequence.GetCoordinate(i - 1), sequence.GetCoordinate(i));
                if (double.IsFinite(s)) sum += s;
            }
        }
        return sum;
    }

    /// <summary>Points along the geodesic of each segment, at most a spacing apart; lines cut at the antimeridian.</summary>
    // GeometryTransformer keeps the factory (so the SRID), the structure (holes, parts) and the
    // type; only the coordinate sequences are rebuilt here, always with new Coordinate objects.
    // Unlike NTS's planar Densifier, polygons are not passed through Buffer(0) afterwards: a
    // geodesic bulges by metres on a ring hundreds of km wide, and Buffer(0) would rewrite the
    // ring's order and start for a case that practically never arises.
    internal sealed class Densifier(double spacing) : global::NetTopologySuite.Geometries.Utilities.GeometryTransformer
    {
        protected override CoordinateSequence TransformCoordinates(CoordinateSequence coords, Geometry parent)
        {
            var points = new List<Coordinate>(coords.Count);
            for (int i = 0; i < coords.Count; i++)
            {
                var b = coords.GetCoordinate(i);
                if (i > 0) AddBetween(points, coords.GetCoordinate(i - 1), b);
                points.Add(b.Copy());
            }
            return Factory.CoordinateSequenceFactory.Create(points.ToArray());
        }

        // Lines are cut at the antimeridian, rings are not (cutting a polygon is another job: the
        // pieces need new edges along 180). The maintainer's choice, 2026-12-23. RFC 7946, 3.1.9: a
        // geometry that crosses it "SHOULD be represented by cutting it in two such that neither
        // part's representation crosses the antimeridian"; Turf's greatCircle does the same. Uncut,
        // 179.9 followed by -179.9 is drawn the long way round by everything that maps longitude
        // linearly, VL.Mapsui and VL.Globe included.
        protected override Geometry TransformLineString(LineString geom, Geometry parent)
        {
            var pieces = Pieces(geom);
            return pieces.Length == 1 ? pieces[0] : Factory.CreateMultiLineString(pieces);
        }

        // The base class builds what the parts happen to be, which with one part cut is a collection
        // holding a MultiLineString.
        protected override Geometry TransformMultiLineString(MultiLineString geom, Geometry parent)
            => Factory.CreateMultiLineString(geom.Geometries.SelectMany(line => Pieces((LineString)line)).ToArray());

        LineString[] Pieces(LineString line)
        {
            var coords = line.CoordinateSequence;
            if (coords.Count == 0) return [Factory.CreateLineString()];

            var pieces = new List<List<Coordinate>> { new() { coords.GetCoordinateCopy(0) } };
            var first = pieces[0][0];
            if (IsPosition(first)) first.X = Wrap(first.X);
            for (int i = 1; i < coords.Count; i++)
                AddSegment(pieces, coords.GetCoordinate(i - 1), coords.GetCoordinate(i));
            return pieces.Select(p => Factory.CreateLineString(Factory.CoordinateSequenceFactory.Create(p.ToArray()))).ToArray();
        }

        static bool IsPosition(Coordinate c) => double.IsFinite(c.X) && Math.Abs(c.Y) <= 90;

        // Exact, and leaves -180..180 as it is, both ends included.
        static double Wrap(double lon) => Math.IEEERemainder(lon, 360);

        // Longitudes are followed unrolled (LongUnroll), so a crossing is 180 or -180 lying between two
        // neighbours. The start is the last point written, not a: at 180 the two differ in sign when the
        // line arrived from the other side.
        void AddSegment(List<List<Coordinate>> pieces, Coordinate a, Coordinate b)
        {
            const GeodesicFlags what = GeodesicFlags.Latitude | GeodesicFlags.Longitude | GeodesicFlags.DistanceIn | GeodesicFlags.LongUnroll;
            var end = b.Copy();
            if (!IsPosition(a) || !IsPosition(b))
            {
                if (IsPosition(b)) end.X = Wrap(b.X);
                pieces[^1].Add(end);
                return;
            }

            end.X = Wrap(b.X);
            double start = pieces[^1][^1].X;
            var line = Earth.InverseLine(a.Y, start, b.Y, end.X, what);
            double length = line.Distance;
            int n = length > spacing ? (int)Math.Min(Math.Ceiling(length / spacing), GeodesicNodes.MaxVertices + 1) : 1;
            bool hasZ = !double.IsNaN(a.Z) && !double.IsNaN(b.Z);

            (double Lat, double Lon) At(double s)
            {
                line.GenPosition(false, s, what, out double lat, out double lon, out _, out _, out _, out _, out _, out _);
                return (lat, lon);
            }
            Coordinate Point(double s, double lat) => hasZ ? new CoordinateZ(double.NaN, lat, a.Z + (b.Z - a.Z) * (s / length)) : new Coordinate(double.NaN, lat);

            // Over a pole the longitude jumps by 180: nothing is crossed, and the two meridians are
            // the ends' own.
            if (Math.Abs(Wrap(end.X - start)) >= 180 - 1e-12)
            {
                for (int k = 1; k < n; k++)
                {
                    var (lat, lon) = At(length * k / n);
                    var point = Point(length * k / n, lat);
                    point.X = Math.Abs(Wrap(lon - start)) < 90 ? start : end.X;
                    pieces[^1].Add(point);
                }
                pieces[^1].Add(end);
                return;
            }

            double s0 = 0, u0 = start;
            for (int k = 1; k <= n; k++)
            {
                double s1 = length * k / n;
                var (lat, u1) = At(s1);
                // the end's own longitude, in the turn the line arrives in: 180 must not come out as 180.00000000000003
                if (k == n) u1 = end.X + 360 * Math.Round((u1 - end.X) / 360);

                double edge = u1 > u0 ? 180 : -180;
                if (Math.Min(u0, u1) < edge && edge < Math.Max(u0, u1))
                {
                    double lo = s0, hi = s1;
                    for (int i = 0; i < 60; i++)
                    {
                        double mid = (lo + hi) / 2;
                        if (At(mid).Lon < edge == u0 < edge) lo = mid; else hi = mid;
                    }
                    Step(pieces, u0, edge, Point(hi, At(hi).Lat));
                    u0 = edge;
                }
                Step(pieces, u0, u1, k == n ? end : Point(s1, lat));
                (s0, u0) = (s1, u1);
            }
        }

        // One step that crosses nothing, from u0 to u1. It lies in one turn of the earth, which its middle
        // tells; when that is not the turn of the last point, a new piece starts there on the other side.
        static void Step(List<List<Coordinate>> pieces, double u0, double u1, Coordinate to)
        {
            double turn = 360 * Math.Round((u0 + u1) / 720);
            var last = pieces[^1][^1];
            double from = Math.Clamp(u0 - turn, -180, 180);
            if (Math.Abs(from - last.X) > 180)
            {
                var again = last.Copy();
                again.X = from;
                if (pieces[^1].Count == 1) pieces[^1][0] = again;   // a line that starts at 180 and leaves it
                else pieces.Add([again]);
            }
            double x = Math.Clamp(u1 - turn, -180, 180);
            // An end keeps its longitude to the last bit, but for the sign of 180; a point between comes with NaN.
            if (!(Math.Abs(to.X) < 180)) to.X = x;
            pieces[^1].Add(to);
        }

        void AddBetween(List<Coordinate> points, Coordinate a, Coordinate b)
        {
            var line = Earth.InverseLine(a.Y, a.X, b.Y, b.X,
                GeodesicFlags.Latitude | GeodesicFlags.Longitude | GeodesicFlags.DistanceIn);
            double s13 = line.Distance;
            // NaN (an ordinate that is not a position) or a segment already short enough: nothing
            // to add. The caller has raised the spacing so the whole geometry gains at most
            // GeodesicNodes.MaxVertices points; the Math.Min is a second bound for one segment alone.
            if (!(s13 > spacing) || double.IsInfinity(s13)) return;
            int n = (int)Math.Min(Math.Ceiling(s13 / spacing), GeodesicNodes.MaxVertices + 1);
            bool hasZ = !double.IsNaN(a.Z) && !double.IsNaN(b.Z);
            for (int k = 1; k < n; k++)
            {
                double t = (double)k / n;
                // Longitudes come back in -180..180; a ring is not cut at the antimeridian (above).
                line.Position(s13 * t, out double lat, out double lon);
                points.Add(hasZ ? new CoordinateZ(lon, lat, a.Z + (b.Z - a.Z) * t) : new Coordinate(lon, lat));
            }
        }
    }
}
