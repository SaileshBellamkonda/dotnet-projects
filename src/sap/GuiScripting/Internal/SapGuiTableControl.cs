// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The late-bound <see cref="ISapGuiTableControl"/>.
/// </summary>
/// <remarks>
/// <para>
/// A table control shows a window of rows and has no scroll-independent row access, so a read moves the vertical scrollbar page by page. A server round-trip invalidates
/// component references, so every page re-resolves the table by its ID. Reading the scrollbar needs separate property reads because <c>InvokeMember</c> accepts no dotted
/// member paths.
/// </para>
/// </remarks>
internal sealed class SapGuiTableControl : SapGuiComponent, ISapGuiTableControl
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiTableControl"/> class.
	/// </summary>
	/// <param name="session">The session that tracks the COM object.</param>
	/// <param name="comObject">The component COM object.</param>
	/// <param name="componentType">The component type that SAP GUI reported.</param>
	internal SapGuiTableControl(SapGuiSession session, object comObject, SapGuiComponentType componentType)
		: base(session, comObject, componentType)
	{
	}

	/// <inheritdoc />
	public int RowCount => Dispatcher.GetInt32(ComObject, SapGuiMembers.ROW_COUNT);

	/// <inheritdoc />
	public IReadOnlyList<string> ColumnTitles
	{
		get
		{
			List<object?> columns = Dispatcher.ReadCollection(Dispatcher.GetProperty(ComObject, SapGuiMembers.COLUMNS));
			try
			{
				return [.. columns.OfType<object>().Select(column => Dispatcher.GetString(column, SapGuiMembers.TITLE))];
			}
			finally
			{
				Dispatcher.ReleaseAll(columns.OfType<object>());
			}
		}
	}

	/// <inheritdoc />
	public IReadOnlyList<IReadOnlyList<string>> ReadRows()
	{
		string id = Id;
		int total = RowCount;
		int columnCount = ColumnTitles.Count;
		List<IReadOnlyList<string>> rows = [];

		int position = 0;
		while (position < total)
		{
			(int actual, int maximum) = ScrollTo(position);
			Refresh(id);

			int visible = VisibleRowCount;
			if (visible <= 0)
			{
				break;
			}

			for (int index = 0; index < visible && actual + index < total; index++)
			{
				if (actual + index < rows.Count)
				{
					continue;
				}

				List<string>? cells = TryReadVisibleRow(index, columnCount);
				if (cells is null)
				{
					// SAP GUI counts lines behind the last row, which have no cells.
					return rows;
				}

				rows.Add(cells);
			}

			if (actual >= maximum)
			{
				break;
			}

			position = Math.Min(actual + visible, maximum);
		}

		return rows;
	}

	/// <inheritdoc />
	public void SelectRow(int absoluteRow)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(absoluteRow);

		string id = Id;
		ScrollTo(absoluteRow);
		Refresh(id);

		object row = Dispatcher.Invoke(ComObject, SapGuiMembers.GET_ABSOLUTE_ROW, absoluteRow)
			?? throw Session.Failed(new SapGuiException($"The table control has no row {absoluteRow}.") { MemberName = SapGuiMembers.GET_ABSOLUTE_ROW });
		try
		{
			Dispatcher.SetProperty(row, SapGuiMembers.SELECTED, true);
		}
		finally
		{
			Dispatcher.Release(row);
		}

		WaitReady();
	}

	private int VisibleRowCount => Dispatcher.GetInt32(ComObject, SapGuiMembers.VISIBLE_ROW_COUNT);

	// SAP GUI replaces the table object on every round-trip; the wrapper follows it, so that the caller can keep using the same instance.
	private void Refresh(string id) => ComObject = ((SapGuiTableControl)Session.FindById<ISapGuiTableControl>(id)).ComObject;

	private (int Position, int Maximum) ScrollTo(int position)
	{
		object scrollbar = Dispatcher.GetProperty(ComObject, SapGuiMembers.VERTICAL_SCROLLBAR)
			?? throw Session.Failed(new SapGuiException("The table control has no vertical scrollbar.") { MemberName = SapGuiMembers.VERTICAL_SCROLLBAR });
		try
		{
			// SAP GUI ignores a position behind the maximum instead of stopping at it.
			int maximum = Dispatcher.GetInt32(scrollbar, SapGuiMembers.MAXIMUM);
			Dispatcher.SetProperty(scrollbar, SapGuiMembers.POSITION, Math.Min(position, maximum));
			WaitReady();

			return (Dispatcher.GetInt32(scrollbar, SapGuiMembers.POSITION), maximum);
		}
		finally
		{
			Dispatcher.Release(scrollbar);
		}
	}

	private List<string>? TryReadVisibleRow(int visibleIndex, int columnCount)
	{
		try
		{
			return ReadVisibleRow(visibleIndex, columnCount);
		}
		catch (SapGuiException ex) when (ComHResults.IsInvalidArgument(ex))
		{
			return null;
		}
		catch (SapGuiException ex)
		{
			Session.Failed(ex);
			throw;
		}
	}

	private List<string> ReadVisibleRow(int visibleIndex, int columnCount)
	{
		// The raw dispatcher: reading past the last row is how the end is found, not a failure to capture.
		IComDispatcher dispatcher = Session.Context.Dispatcher;
		List<string> cells = new(columnCount);
		for (int column = 0; column < columnCount; column++)
		{
			object? cell = dispatcher.Invoke(ComObject, SapGuiMembers.GET_CELL, visibleIndex, column);
			if (cell is null)
			{
				cells.Add(string.Empty);
				continue;
			}

			try
			{
				cells.Add(dispatcher.GetString(cell, SapGuiMembers.TEXT));
			}
			finally
			{
				dispatcher.Release(cell);
			}
		}

		return cells;
	}
}
