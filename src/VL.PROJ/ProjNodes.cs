using NetTopologySuite.Geometries;
using VL.Core.Import;

namespace VL.PROJ;

// Category PROJ, straight from the namespace: [SkipCategory] drops the type level, so the nodes
// sit in PROJ itself rather than PROJ.ProjNodes.
//
// The /// text is the tooltip (family rule, NodeDocsTests): one-line summary, short remarks, one
// line per pin, plain text. The reasoning lives here.
//
// Reproject reads the SOURCE CRS from the geometry's SRID and never takes it as a pin: the CRS
// travels with the data (docs/DESIGN.md, "The model"). An unknown SRID (0 or -1) is refused, not
// guessed. On any failure the input comes back unchanged with Success false and a reason - the
// same contract as VL.NetTopologySuite's FromWKT - so a patch can be wired before it is right.
// Success and Error Message are the last two outputs, the family's rule since 2026-12-09. Until
// 0.0.2-alpha there was a Message instead, which on success warned of coordinates outside the area
// a system is meant for; Error Message is empty on success, so In Area Of Use carries that.
// Its first parameter and its return are both Geometry, so VL names the output pin Output (the
// family's fluent rule), like Buffer's.

/// <summary>
/// Nodes that move geometry between coordinate reference systems with PROJ.
/// </summary>
[SkipCategory]
public static class ProjNodes
{
    /// <summary>
    /// Moves a geometry into another coordinate reference system.
    /// </summary>
    /// <remarks>
    /// The geometry's SRID says what CRS it is in now; set it first if it is 0.
    /// Coordinates are x = east: longitude, latitude for geographic systems.
    /// </remarks>
    /// <param name="geometry">The geometry, with the SRID of the CRS it is in.</param>
    /// <param name="toSRID">The EPSG code to move it to, for example 4326 for WGS 84 longitude and latitude.</param>
    /// <param name="accuracy">How accurate PROJ says the move is, in metres; -1 when unknown.</param>
    /// <param name="inAreaOfUse">False when coordinates lie outside the area either system is meant for. They are moved all the same.</param>
    /// <param name="success">False when it could not be moved; the geometry then comes out unchanged.</param>
    /// <param name="errorMessage">Why it could not be moved. Empty when it was, or when there is no geometry.</param>
    /// <returns>The moved geometry, carrying the new SRID.</returns>
    public static Geometry? Reproject(
        Geometry? geometry,
        [Pin(Name = "To SRID")] int toSRID,
        out double accuracy,
        [Pin(Name = "In Area Of Use")] out bool inAreaOfUse,
        out bool success,
        [Pin(Name = "Error Message")] out string errorMessage)
    {
        if (geometry is null)
        {
            accuracy = -1;
            inAreaOfUse = false;
            success = false;
            errorMessage = "";
            return null;
        }
        success = Engine.Reproject(geometry, toSRID, out var result, out accuracy, out inAreaOfUse, out errorMessage);
        return result;
    }

    /// <summary>
    /// Says what an EPSG code is.
    /// </summary>
    /// <remarks>
    /// Area Of Use is where the system is meant to be used, in longitude and latitude.
    /// </remarks>
    /// <param name="srid">The EPSG code, for example 28992.</param>
    /// <param name="name">Its name, for example Amersfoort / RD New.</param>
    /// <param name="isGeographic">True for longitude and latitude in degrees, false for a projected system.</param>
    /// <param name="units">The unit of its coordinates, for example metre or degree.</param>
    /// <param name="areaOfUse">Where it is meant to be used, as a longitude and latitude rectangle with SRID 4326.</param>
    /// <param name="success">False when the code is unknown.</param>
    /// <param name="errorMessage">Why the code is not known. Empty when it is.</param>
    public static void CRS(
        [Pin(Name = "SRID")] int srid,
        out string name,
        out bool isGeographic,
        out string units,
        out Geometry? areaOfUse,
        out bool success,
        [Pin(Name = "Error Message")] out string errorMessage)
    {
        success = Engine.Describe(srid, out var info, out errorMessage);
        name = info.Name;
        isGeographic = info.IsGeographic;
        units = info.Units;
        areaOfUse = info.AreaOfUse is { } e ? Wgs84.ToGeometry(e) : null;
    }
}
