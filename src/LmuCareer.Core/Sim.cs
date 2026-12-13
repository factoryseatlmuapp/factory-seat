namespace LmuCareer.Core;

/// <summary>
/// The sim a round is run in and a result came from. Lmu comes first so every save written
/// before sims were tracked reads as LMU without an upgrade step.
/// </summary>
public enum Sim { Lmu, Rf2, RaceRoom }
