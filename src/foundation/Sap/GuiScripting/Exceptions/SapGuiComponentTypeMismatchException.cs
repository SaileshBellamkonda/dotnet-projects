// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Exceptions;

/// <summary>
/// The error raised when a component exists but is not of the requested typed interface.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ISapGuiSession.FindById{T}"/> raises it when the component maps to a different wrapper than <c>T</c>. <see cref="ActualType"/> reports what SAP GUI says the
/// component is, which helps to pick the correct interface.
/// </para>
/// </remarks>
public class SapGuiComponentTypeMismatchException : SapGuiException
{
	/// <summary>Initializes a new instance of the <see cref="SapGuiComponentTypeMismatchException"/> class.</summary>
	public SapGuiComponentTypeMismatchException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiComponentTypeMismatchException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public SapGuiComponentTypeMismatchException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiComponentTypeMismatchException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public SapGuiComponentTypeMismatchException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>
	/// Gets the ID of the component.
	/// </summary>
	/// <value>The ID; empty when the exception was created without one.</value>
	public string ComponentId { get; init; } = string.Empty;

	/// <summary>
	/// Gets the typed interface that was requested.
	/// </summary>
	/// <value>The requested interface, or <see langword="null"/> when the exception was created without one.</value>
	public Type? ExpectedType { get; init; }

	/// <summary>
	/// Gets the type that SAP GUI reports for the component.
	/// </summary>
	/// <value>The reported type; <see cref="SapGuiComponentType.Unknown"/> when the exception was created without one.</value>
	public SapGuiComponentType ActualType { get; init; } = SapGuiComponentType.Unknown;
}
