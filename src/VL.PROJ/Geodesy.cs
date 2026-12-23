using System;
using System.Collections.Generic;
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

    /// <summary>Points along the geodesic of each segment, at most a spacing apart.</summary>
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
                // Longitudes come back in -180..180, so a line across the antimeridian keeps its
                // points there and is not split (the maintainer's decision: the globe draws it).
                line.Position(s13 * t, out double lat, out double lon);
                points.Add(hasZ ? new CoordinateZ(lon, lat, a.Z + (b.Z - a.Z) * t) : new Coordinate(lon, lat));
            }
        }
    }
}
