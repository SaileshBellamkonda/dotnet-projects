// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.Ui;

/// <summary>A working copy of a dashboard. Nothing is stored until the definition is saved.</summary>
public sealed class DashboardDraft
{
	private const int MAXIMUM_WIDGETS = 24;

	private static readonly string[] _heights = ["small", "medium", "large"];

	private readonly string _original;

	/// <summary>Initializes a new instance of the <see cref="DashboardDraft"/> class.</summary>
	/// <param name="definition">The definition to work on; it is copied.</param>
	/// <param name="version">The stored version the definition was read at; zero for a dashboard not yet stored.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="definition"/> is <see langword="null"/>.</exception>
	public DashboardDraft(DashboardDefinition definition, long version)
	{
		ArgumentNullException.ThrowIfNull(definition);

		_original = DashboardDefinitionJson.Serialize(definition);
		Definition = DashboardDefinitionJson.Deserialize(_original);
		Version = version;
	}

	/// <summary>Gets the definition as edited so far.</summary>
	/// <value>The definition as edited so far.</value>
	public DashboardDefinition Definition { get; private set; }

	/// <summary>Gets the stored version the draft started from.</summary>
	/// <value>The stored version the draft started from.</value>
	public long Version { get; }

	/// <summary>Gets whether the definition differs from the one the draft started from.</summary>
	/// <value><see langword="true"/> when the definition differs from the one the draft started from.</value>
	public bool IsDirty => !string.Equals(DashboardDefinitionJson.Serialize(Definition), _original, StringComparison.Ordinal);

	/// <summary>Gets whether another widget fits.</summary>
	/// <value><see langword="true"/> when another widget fits.</value>
	public bool CanAdd => Definition.Widgets.Count < MAXIMUM_WIDGETS;

	/// <summary>Sets the title and the description.</summary>
	/// <param name="title">The title.</param>
	/// <param name="description">The description.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public void Describe(string title, string description)
	{
		ArgumentNullException.ThrowIfNull(title);
		ArgumentNullException.ThrowIfNull(description);

		Definition = Definition with { Title = title, Description = description };
	}

	/// <summary>Sets the time range and the refresh interval a viewer starts with.</summary>
	/// <param name="range">The time range as an ISO 8601 duration.</param>
	/// <param name="refreshSeconds">The refresh interval; zero is off.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="range"/> is <see langword="null"/>.</exception>
	public void SetDefaults(string range, int refreshSeconds)
	{
		ArgumentNullException.ThrowIfNull(range);

		Definition = Definition with
		{
			TimeRange = Definition.TimeRange with { Last = range },
			RefreshSeconds = refreshSeconds,
		};
	}

	/// <summary>Adds a widget at the end, under an id of its own.</summary>
	/// <param name="widget">The widget.</param>
	/// <returns>The id the widget has in the draft.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="widget"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the dashboard is full.</exception>
	public string Add(DashboardWidget widget)
	{
		ArgumentNullException.ThrowIfNull(widget);

		if (!CanAdd)
		{
			throw new InvalidOperationException("The dashboard holds no more widgets.");
		}

		string id = NewId();
		Set([.. Definition.Widgets, widget with { Id = id }]);

		return id;
	}

	/// <summary>Puts a widget in the place of the one with the same id.</summary>
	/// <param name="widget">The changed widget.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="widget"/> is <see langword="null"/>.</exception>
	public void Replace(DashboardWidget widget)
	{
		ArgumentNullException.ThrowIfNull(widget);

		Set([.. Definition.Widgets.Select(current => string.Equals(current.Id, widget.Id, StringComparison.Ordinal) ? widget : current)]);
	}

	/// <summary>Moves a widget earlier or later.</summary>
	/// <param name="id">The id of the widget.</param>
	/// <param name="offset">How many places; negative is earlier.</param>
	/// <returns>Whether it moved.</returns>
	public bool Move(string id, int offset)
	{
		int index = IndexOf(id);
		int target = index + offset;

		if (index < 0 || offset == 0 || target < 0 || target >= Definition.Widgets.Count)
		{
			return false;
		}

		List<DashboardWidget> widgets = [.. Definition.Widgets];
		DashboardWidget moved = widgets[index];
		widgets.RemoveAt(index);
		widgets.Insert(target, moved);
		Set(widgets);

		return true;
	}

	/// <summary>Makes a widget wider or narrower, between 1 and 12 columns.</summary>
	/// <param name="id">The id of the widget.</param>
	/// <param name="columns">How many columns; negative is narrower.</param>
	/// <returns>Whether the width changed.</returns>
	public bool Resize(string id, int columns) => Change(id, widget => widget with { Width = Math.Clamp(widget.Width + columns, 1, 12) });

	/// <summary>Makes a widget taller or shorter.</summary>
	/// <param name="id">The id of the widget.</param>
	/// <param name="steps">How many of the three heights; negative is shorter.</param>
	/// <returns>Whether the height changed.</returns>
	public bool ChangeHeight(string id, int steps) => Change(id, widget =>
	{
		int current = Array.IndexOf(_heights, widget.Height);

		return widget with { Height = _heights[Math.Clamp((current < 0 ? 1 : current) + steps, 0, _heights.Length - 1)] };
	});

	/// <summary>Puts a copy of a widget right after it.</summary>
	/// <param name="id">The id of the widget.</param>
	/// <returns>The id of the copy, or <see langword="null"/> when there is no such widget or no room.</returns>
	public string? Duplicate(string id)
	{
		int index = IndexOf(id);

		if (index < 0 || !CanAdd)
		{
			return null;
		}

		string copy = NewId();
		List<DashboardWidget> widgets = [.. Definition.Widgets];
		widgets.Insert(index + 1, widgets[index] with { Id = copy });
		Set(widgets);

		return copy;
	}

	/// <summary>Removes a widget.</summary>
	/// <param name="id">The id of the widget.</param>
	/// <returns>Whether there was one.</returns>
	public bool Remove(string id)
	{
		int index = IndexOf(id);

		if (index < 0)
		{
			return false;
		}

		List<DashboardWidget> widgets = [.. Definition.Widgets];
		widgets.RemoveAt(index);
		Set(widgets);

		return true;
	}

	private bool Change(string id, Func<DashboardWidget, DashboardWidget> change)
	{
		int index = IndexOf(id);

		if (index < 0)
		{
			return false;
		}

		DashboardWidget current = Definition.Widgets[index];
		DashboardWidget changed = change(current);

		if (changed.Width == current.Width && string.Equals(changed.Height, current.Height, StringComparison.Ordinal))
		{
			return false;
		}

		Replace(changed);

		return true;
	}

	private int IndexOf(string id)
	{
		for (int index = 0; index < Definition.Widgets.Count; index++)
		{
			if (string.Equals(Definition.Widgets[index].Id, id, StringComparison.Ordinal))
			{
				return index;
			}
		}

		return -1;
	}

	private void Set(IReadOnlyList<DashboardWidget> widgets) => Definition = Definition with { Widgets = widgets };

	private static string NewId() => Guid.NewGuid().ToString("N");
}
