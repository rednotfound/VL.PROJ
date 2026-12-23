using System;
using NetTopologySuite.Geometries;
using VL.Core.Import;

namespace VL.PROJ;

// Category PROJ, as ProjNodes ([SkipCategory]): the four nodes sit beside Reproject and CRS.
//
// Distance, Length, Area and Densify in metres on the earth, 2026-12-23. The maintainer's
// decisions (VL.Globe's docs/DESIGN-GIS-1.md, sections 3 and 4): Karney's geodesics on the WGS84
// ellipsoid, what QGIS, ArcGIS and PROJ's geod measure with; in VL.PROJ, the family's package for
// "where on the earth", rather than in VL.NetTopologySuite, whose library has no ellipsoid (first
// built there on a branch, moved here the same day). Their names are variants in parentheses of
// VL.NetTopologySuite's planar Distance, Length, Area and Densify, which answer in degrees on
// longitude/latitude; the NodeBrowser shows both side by side when a user types the name.
//
// The geometry's SRID is not read: the coordinates are taken as longitude (X) and latitude (Y)
// in degrees whatever it says, as Turf takes GeoJSON. Data in another CRS goes through Reproject
// to 4326 first (the help shows it). A "latitude" beyond 90 gives NaN, never an exception.
//
// The /// text is the tooltip (family rule, NodeDocsTests); the reasoning lives here.

/// <summary>
/// Distances, lengths and areas in metres on the earth, from longitude and latitude.
/// </summary>
[SkipCategory]
public static class GeodesicNodes
{
    // Densify's bound, VL.NetTopologySuite's Defaults.MaxVertices: a 5,570 km line at 1 m would be
    // 5.5 million points sixty times a second, and an IOBox being typed into passes through such
    // values. Each point costs one GeographicLib Position (about a microsecond).
    internal const int MaxVertices = 100_000;

    // Between two Coordinates rather than two Geometries: "how far is it from here to there" is
    // the question (Turf distance, OpenLayers getDistance, PROJ geod -I all take two points), and
    // a position on the earth is one Coordinate pin in this family (the node-design rule,
    // 2026-12-12). NaN when either is missing or not a position, as VL.NetTopologySuite's planar
    // Distance gives NaN for nothing to measure to - 0 would read as "the same place".

    /// <summary>
    /// Returns the shortest distance over the earth between two places, in metres.
    /// </summary>
    /// <remarks>
    /// A and B are longitude (X) and latitude (Y) in degrees, measured along the WGS84 ellipsoid.
    /// NaN when one is missing or its latitude is beyond 90.
    /// </remarks>
    /// <param name="a">The first place, longitude and latitude.</param>
    /// <param name="b">The second place, longitude and latitude.</param>
    [Name("Distance (Geodesic)")]
    public static double DistanceGeodesic(Coordinate? a, Coordinate? b)
        => a is null || b is null ? double.NaN : Geodesy.Distance(a, b);

    // As the planar Length: every line, a polygon's rings including its holes, points 0, null 0.
    // Turf length, ArcGIS geodeticLength.

    /// <summary>
    /// Returns the length of a line, or the perimeter of a polygon, in metres on the earth.
    /// </summary>
    /// <remarks>
    /// The coordinates are longitude (X) and latitude (Y) in degrees, measured along the WGS84 ellipsoid.
    /// A polygon's perimeter includes its holes.
    /// </remarks>
    /// <param name="geometry">A geometry in longitude and latitude.</param>
    [Name("Length (Geodesic)")]
    public static double LengthGeodesic(Geometry? geometry)
        => geometry is null ? 0 : Geodesy.Length(geometry);

    // As the planar Area: holes subtracted, a multipolygon's parts summed, points and lines 0,
    // null 0. Each ring's area is taken without its sign, so a ring wound clockwise measures the
    // same as one wound counter-clockwise. Turf area, ArcGIS geodeticArea, GeographicLib's
    // PolygonArea.

    /// <summary>
    /// Returns the geometry's area in square metres on the earth.
    /// </summary>
    /// <remarks>
    /// The coordinates are longitude (X) and latitude (Y) in degrees, measured on the WGS84 ellipsoid.
    /// Holes are subtracted. Points and lines have no area.
    /// </remarks>
    /// <param name="geometry">A geometry in longitude and latitude.</param>
    [Name("Area (Geodesic)")]
    public static double AreaGeodesic(Geometry? geometry)
        => geometry is null ? 0 : Geodesy.Area(geometry);

    // A great circle, or rather its ellipsoidal version: the planar Densify adds points along the
    // straight longitude/latitude line, this one along the geodesic, which is how a flight path
    // from London to New York curves north. As ArcGIS's geodeticDensifyOperator by length, PROJ
    // geod's +del_S, Turf's greatCircle by spacing.
    //
    // Each segment is cut into equal pieces, as few as keep each one at most Spacing long (the
    // planar Densifier's rule). The endpoints are the input's own; Z is interpolated. A line is
    // cut at the antimeridian, a polygon is not (Geodesy.Densifier says why).
    //
    // 0 or less changes nothing, as VL.NetTopologySuite's planar Densify (NTS throws there; 0 is
    // the default, as Buffer and Simplify have it). The spacing is raised until the whole geometry
    // gains at most MaxVertices points - its geodesic length over that count, segments that are no
    // position left out so one bad vertex cannot lift the bound. Null gives an empty collection,
    // never null (family rule: a node never returns null).

    /// <summary>
    /// Adds points along the earth's shortest path, so that no segment is longer than a spacing.
    /// </summary>
    /// <remarks>
    /// The coordinates are longitude (X) and latitude (Y) in degrees; the spacing is in metres. 0 leaves the geometry as it is, uncut too.
    /// A line crossing 180° longitude comes out in two parts, as GeoJSON wants (RFC 7946); a polygon is not cut.
    /// At most 100000 points are added.
    /// </remarks>
    /// <param name="geometry">A geometry in longitude and latitude.</param>
    /// <param name="spacing">The longest a segment may be, in metres. 0 changes nothing.</param>
    [Name("Densify (Geodesic)")]
    public static Geometry DensifyGeodesic(Geometry? geometry, double spacing = 0)
    {
        if (geometry is null) return Empty.CreateGeometryCollection();
        if (!(spacing > 0) || geometry.IsEmpty) return geometry.Copy();

        spacing = Math.Max(spacing, Geodesy.FiniteLength(geometry) / MaxVertices);
        return new Geodesy.Densifier(spacing).Transform(geometry);
    }

    static readonly GeometryFactory Empty = new();
}
