namespace LmuCareer.Core;

/// <summary>
/// A band of parallel series of about the same level. Content makes a tier wider, never the ladder
/// taller, so every Factory Seat career climbs the same four steps.
/// </summary>
public enum Tier { Junior, Mid, Advanced, Expert }

/// <summary>The kind of racing a series is; reputation is earned per discipline. Historic is a side world, not a ladder.</summary>
public enum Discipline { OpenWheel, SportsGt, Touring, Prototype, Historic }
