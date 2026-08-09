// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Components;

/// <summary>
/// One bar of a <c>GanttTimeline</c>: something that started at an instant and has ended or is still going on.
/// </summary>
public sealed record GanttItem
{
	/// <summary>
	/// Describes a bar.
	/// </summary>
	/// <param name="id">Identifies the bar within its timeline.</param>
	/// <param name="label">The name shown beside the bar.</param>
	/// <param name="start">When it started.</param>
	/// <param name="end">When it ended, or <see langword="null"/> while it is still going on.</param>
	/// <exception cref="ArgumentNullException"><paramref name="id"/> or <paramref name="label"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="id"/> or <paramref name="label"/> is empty or white space.</exception>
	public GanttItem(string id, string label, DateTimeOffset start, DateTimeOffset? end = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ArgumentException.ThrowIfNullOrWhiteSpace(label);

		Id = id;
		Label = label;
		Start = start;
		End = end;
	}

	/// <summary>
	/// Gets what identifies the bar within its timeline.
	/// </summary>
	/// <value>A non-empty <see langword="string"/>, unique among the items shown together.</value>
	public string Id { get; }

	/// <summary>
	/// Gets the name shown beside the bar.
	/// </summary>
	/// <value>A non-empty <see langword="string"/>.</value>
	public string Label { get; }

	/// <summary>
	/// Gets when it started.
	/// </summary>
	/// <value>The start of the bar.</value>
	public DateTimeOffset Start { get; }

	/// <summary>
	/// Gets when it ended.
	/// </summary>
	/// <value>The end of the bar, or <see langword="null"/> while it is still going on.</value>
	public DateTimeOffset? End { get; }

	/// <summary>
	/// Gets the meaning of the bar, which colours it.
	/// </summary>
	/// <value><see cref="UiTone.Primary"/> by default. Not used when <see cref="Lane"/> is set.</value>
	public UiTone Tone { get; init; } = UiTone.Primary;

	/// <summary>
	/// Gets the chart lane whose colour the bar takes.
	/// </summary>
	/// <value>A number from zero, wrapped around <see cref="UiChartLanes.Count"/>, or <see langword="null"/> to use <see cref="Tone"/>.</value>
	public int? Lane { get; init; }

	/// <summary>
	/// Gets what is said about the bar besides its timing, such as its status.
	/// </summary>
	/// <value>A short text that joins the text alternative of the bar, or <see langword="null"/>.</value>
	public string? Detail { get; init; }
}
