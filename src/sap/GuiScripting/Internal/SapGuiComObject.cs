// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Base class of the wrappers that own a COM object and the wrappers that they hand out.
/// </summary>
/// <remarks>
/// <para>
/// Disposing the wrapper disposes the children it adopted and then releases its own COM object once. Disposal is idempotent, so a caller may dispose a child earlier than
/// its owner.
/// </para>
/// </remarks>
internal abstract class SapGuiComObject : IDisposable
{
	private readonly List<IDisposable> _adopted = [];
	private bool _disposed;

	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiComObject"/> class.
	/// </summary>
	/// <param name="context">The shared collaborators.</param>
	/// <param name="comObject">The COM object; the wrapper takes over the reference and releases it on disposal.</param>
	protected SapGuiComObject(SapGuiContext context, object comObject)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(comObject);

		Context = context;
		ComObject = comObject;
	}

	/// <summary>Gets the shared collaborators.</summary>
	internal SapGuiContext Context { get; }

	/// <summary>Gets the wrapped COM object.</summary>
	internal object ComObject { get; }

	/// <summary>
	/// Makes this wrapper responsible for disposing a child.
	/// </summary>
	/// <typeparam name="T">The type of the child.</typeparam>
	/// <param name="child">The child to adopt.</param>
	/// <returns>The child.</returns>
	internal T Adopt<T>(T child)
		where T : IDisposable
	{
		ThrowIfDisposed();
		_adopted.Add(child);
		return child;
	}

	/// <summary>
	/// Disposes a child that this wrapper adopted and stops tracking it.
	/// </summary>
	/// <param name="child">The child to dispose.</param>
	internal void DisposeChild(IDisposable child)
	{
		_adopted.Remove(child);
		child.Dispose();
	}

	/// <inheritdoc />
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		for (int index = _adopted.Count - 1; index >= 0; index--)
		{
			_adopted[index].Dispose();
		}

		_adopted.Clear();
		OnDisposing();
		Context.Dispatcher.Release(ComObject);
	}

	/// <summary>
	/// Releases what the derived wrapper holds beyond its COM object and its adopted children.
	/// </summary>
	protected virtual void OnDisposing()
	{
	}

	/// <summary>
	/// Raises <see cref="ObjectDisposedException"/> when the wrapper has been disposed.
	/// </summary>
	protected void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
