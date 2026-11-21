// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// How many fixtures of a tree fall into each group that the contract treats in its own way.
/// </summary>
/// <param name="Total">The number of fixtures.</param>
/// <param name="WithoutEntry">The fixtures for which the provider has no entry: they must give <see cref="ParseStatus.TemplateNotFound"/>.</param>
/// <param name="MultiTemplate">The fixtures whose entry names several templates, which run as a set and join their records.</param>
/// <param name="EmptyExpected">The fixtures that expect no record: they must give <see cref="ParseStatus.Empty"/>, or <see cref="ParseStatus.Failed"/> when their output is empty or blank.</param>
/// <param name="MultiTemplateAndEmptyExpected">The fixtures that are in both of the two groups above.</param>
internal readonly record struct FixtureGroupCounts(int Total, int WithoutEntry, int MultiTemplate, int EmptyExpected, int MultiTemplateAndEmptyExpected);
