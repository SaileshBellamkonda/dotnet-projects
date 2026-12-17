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

		IComDispatcher dispatcher = Context.Dispatcher;
		object userArea = Acquire(USER_AREA_ID);
		foreach (string typeName in SapGuiComponentFactory.GetLabelLookupTypeNames(typeof(T)))
		{
			object? com;
			try
			{
				com = dispatcher.Invoke(userArea, SapGuiMembers.FIND_BY_LABEL, label, typeName);
			}
			catch (SapGuiException ex) when (ComHResults.IsComponentNotFound(ex))
			{
				continue;
			}

			if (com is null)
			{
				continue;
			}

			Track(com);
			if (Wrap(com) is T typed)
			{
				return typed;
			}

			ReleaseTracked(com);
		}

		throw new SapGuiComponentNotFoundException($"No {typeof(T).Name} with the label '{label}' was found.") { ComponentId = USER_AREA_ID };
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
