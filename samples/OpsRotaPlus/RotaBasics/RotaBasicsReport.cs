// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.RotaBasics;

/// <summary>Who was on call at one of the moments the sample asks about.</summary>
/// <param name="Moment">What the moment shows.</param>
/// <param name="At">The moment, in UTC.</param>
/// <param name="Names">The full names of the people on call.</param>
internal sealed record OnCallAnswer(string Moment, DateTime At, IReadOnlyList<string> Names);

/// <summary>What the sample found.</summary>
/// <param name="Members">The full names of the members of the group, in order of name.</param>
/// <param name="Answers">The answers, in the order they were asked.</param>
internal sealed record RotaBasicsReport(IReadOnlyList<string> Members, IReadOnlyList<OnCallAnswer> Answers);
