// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

internal sealed partial class SapGuiSession
{
	/// <inheritdoc />
	public ISapGuiComponent FindById(string id)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ThrowIfDisposed();

		return Wrap(Acquire(id));
	}

	/// <inheritdoc />
	public T FindById<T>(string id)
		where T : class, ISapGuiComponent
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ThrowIfDisposed();

		object com = Acquire(id);
		ISapGuiComponent component = Wrap(com);
		if (component is T typed)
		{
			return typed;
		}

		ReleaseTracked(com);
		throw new SapGuiComponentTypeMismatchException(string.Create(CultureInfo.InvariantCulture, $"Component '{id}' is a {component.ComponentType}, not a {typeof(T).Name}."))
		{
			ComponentId = id,
			ExpectedType = typeof(T),
			ActualType = component.ComponentType,
		};
	}

	/// <inheritdoc />
	public bool TryFindById<T>(string id, [NotNullWhen(true)] out T? component)
		where T : class, ISapGuiComponent
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ThrowIfDisposed();

		object? com = TryAcquire(id);
		if (com is not null)
		{
			if (Wrap(com) is T typed)
			{
				component = typed;
				return true;
			}

			ReleaseTracked(com);
		}

		component = null;
		return false;
	}

	/// <inheritdoc />
	public T WaitForComponent<T>(string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
		where T : class, ISapGuiComponent
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ThrowIfDisposed();

		return Context.Waiter.For(() => TryFindById(id, out T? component) ? component : null, timeout, $"component '{id}' to exist", cancellationToken);
	}

	/// <inheritdoc />
	public void WaitUntilGone(string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ThrowIfDisposed();

		Context.Waiter.Until(
			() =>
			{
				object? com = TryAcquire(id);
				if (com is null)
				{
					return true;
				}

				ReleaseTracked(com);
				return false;
			},
			timeout,
			$"component '{id}' to disappear",
			cancellationToken);
	}

	/// <inheritdoc />
	public T FindByLabel<T>(string label)
		where T : class, ISapGuiComponent
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(label);
		ThrowIfDisposed();

		IReadOnlyList<SapGuiComponentType> wanted = SapGuiComponentFactory.GetLabelLookupTypes(typeof(T));
		if (wanted.Count > 0)
		{
			object userArea = Acquire(USER_AREA_ID);
			List<object> descendants = [];
			try
			{
				CollectDescendants(userArea, descendants);
				object? match = FindLabelled(descendants, label.Trim(), wanted);
				if (match is not null)
				{
					descendants.Remove(match);
					Track(match);
					return (T)Wrap(match);
				}
			}
			finally
			{
				Context.Dispatcher.ReleaseAll(descendants);
			}
		}

		throw new SapGuiComponentNotFoundException($"No {typeof(T).Name} with the label '{label}' was found.") { ComponentId = USER_AREA_ID };
	}

	/// <inheritdoc />
	public IReadOnlyList<T> FindAll<T>(string? name = null, string rootId = MAIN_WINDOW_ID)
		where T : class, ISapGuiComponent
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(rootId);
		ThrowIfDisposed();

		object root = Acquire(rootId);
		List<object> descendants = [];
		List<T> matches = [];
		try
		{
			CollectDescendants(root, descendants);
			foreach (object com in descendants.ToArray())
			{
				if (name is not null && !string.Equals(Context.Dispatcher.GetString(com, SapGuiMembers.NAME), name, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}

				if (Wrap(com) is T typed)
				{
					descendants.Remove(com);
					Track(com);
					matches.Add(typed);
				}
			}
		}
		finally
		{
			Context.Dispatcher.ReleaseAll(descendants);
		}

		return matches;
	}

	private void CollectDescendants(object container, List<object> found)
	{
		List<object> children = Context.Dispatcher.GetChildren(container);

		// The children are listed before the recursion so that the caller releases them even when a lower level fails.
		int position = found.Count;
		found.AddRange(children);
		foreach (object child in children)
		{
			position++;
			if (!Context.Dispatcher.GetBoolean(child, SapGuiMembers.CONTAINER_TYPE))
			{
				continue;
			}

			int end = found.Count;
			CollectDescendants(child, found);

			// Move the descendants directly behind their container.
			List<object> below = found.GetRange(end, found.Count - end);
			found.RemoveRange(end, below.Count);
			found.InsertRange(position, below);
			position += below.Count;
		}
	}

	// SAP's own FindByLabel returns the first control of a type on the label's line, which can be a text far to the right of the field. The nearest one is taken instead.
	private object? FindLabelled(List<object> components, string label, IReadOnlyList<SapGuiComponentType> wanted)
	{
		IComDispatcher dispatcher = Context.Dispatcher;
		List<(object Com, SapGuiComponentType Type)> typed = [.. components.Select(com => (com, SapGuiComponentFactory.ReadType(dispatcher, com)))];

		bool IsToggle(SapGuiComponentType type) => type is SapGuiComponentType.CheckBox or SapGuiComponentType.RadioButton;
		bool HasText(object com) => string.Equals(dispatcher.GetString(com, SapGuiMembers.TEXT).Trim(), label, StringComparison.Ordinal);
		int Row(object com) => dispatcher.GetInt32(com, SapGuiMembers.CHAR_TOP);
		int Column(object com) => dispatcher.GetInt32(com, SapGuiMembers.CHAR_LEFT);

		// A check box or radio button carries its label as its own text.
		object? own = typed.FirstOrDefault(item => IsToggle(item.Type) && wanted.Contains(item.Type) && HasText(item.Com)).Com;
		if (own is not null)
		{
			return own;
		}

		foreach ((object caption, _) in typed.Where(item => item.Type == SapGuiComponentType.Label && HasText(item.Com)))
		{
			int row = Row(caption);
			int column = Column(caption);
			List<(object Com, SapGuiComponentType Type)> sameRow = [.. typed.Where(item => wanted.Contains(item.Type) && Row(item.Com) == row)];

			object? nearest = sameRow.Where(item => Column(item.Com) > column).OrderBy(item => Column(item.Com)).FirstOrDefault().Com
				?? sameRow.Where(item => IsToggle(item.Type) && Column(item.Com) < column).OrderByDescending(item => Column(item.Com)).FirstOrDefault().Com;
			if (nearest is not null)
			{
				return nearest;
			}
		}

		return null;
	}

	/// <inheritdoc />
	public ISapGuiPopup? GetPopup()
	{
		ThrowIfDisposed();

		object? window = Context.Dispatcher.GetProperty(ComObject, SapGuiMembers.ACTIVE_WINDOW);
		if (window is null)
		{
			return null;
		}

		SapGuiComponentType type = SapGuiComponentFactory.ReadType(Context.Dispatcher, window);
		if (type is SapGuiComponentType.ModalWindow or SapGuiComponentType.MessageWindow)
		{
			Track(window);
			SapGuiLog.PopupOpen(Context.Logger, type);
			return Wrap(window) as ISapGuiPopup;
		}

		Context.Dispatcher.Release(window);
		return null;
	}
}
