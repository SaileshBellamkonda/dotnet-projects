// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The dispatcher of a session whose failures capture the screen.
/// </summary>
/// <remarks>
/// <para>
/// Calls whose failure the library expects and handles go to the raw dispatcher instead, so that they capture nothing.
/// </para>
/// </remarks>
internal sealed class CapturingComDispatcher(IComDispatcher inner, SapGuiSession session) : IComDispatcher
{
	public object? GetProperty(object target, string member, params object?[] args)
	{
		try
		{
			return inner.GetProperty(target, member, args);
		}
		catch (SapGuiException ex)
		{
			session.Failed(ex);
			throw;
		}
	}

	public void SetProperty(object target, string member, object? value)
	{
		try
		{
			inner.SetProperty(target, member, value);
		}
		catch (SapGuiException ex)
		{
			session.Failed(ex);
			throw;
		}
	}

	public object? Invoke(object target, string member, params object?[] args)
	{
		try
		{
			return inner.Invoke(target, member, args);
		}
		catch (SapGuiException ex)
		{
			session.Failed(ex);
			throw;
		}
	}

	public void Release(object? comObject) => inner.Release(comObject);
}
