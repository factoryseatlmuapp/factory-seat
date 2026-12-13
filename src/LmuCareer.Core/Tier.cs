namespace LmuCareer.Core;

/// <summary>
/// A band of parallel series of about the same level. Content makes a tier wider, never the ladder
/// taller, so every Factory Seat career climbs the same four steps.
/// </summary>
public enum Tier { Junior, Mid, Advanced, Expert }

/// <summary>The kind of racing a series is. Reputation is earned per discipline.</summary>
public enum Discipline { Endurance, OpenWheel, Touring, Gt, Historic }
