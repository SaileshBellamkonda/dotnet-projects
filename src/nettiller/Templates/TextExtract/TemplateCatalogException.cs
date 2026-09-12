// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Signals that the catalog of a template source is missing or has errors.
/// </summary>
/// <remarks>
/// <para>
/// An <see cref="InvalidOperationException"/> whose message is safe to show: it names the source in general terms and lists diagnostic codes with line and column, never a path or text of the input. The
/// parser puts the message into the error of a failed parse; the message of any other <see cref="InvalidOperationException"/> is not forwarded, because the parser cannot vouch for it.
/// </para>
/// </remarks>
internal sealed class TemplateCatalogException : InvalidOperationException
{
	/// <summary>Initializes a new instance of the <see cref="TemplateCatalogException"/> class.</summary>
	public TemplateCatalogException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="TemplateCatalogException"/> class.</summary>
	/// <param name="message">The message; it must hold no path and no text of the input.</param>
	public TemplateCatalogException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="TemplateCatalogException"/> class.</summary>
	/// <param name="message">The message; it must hold no path and no text of the input.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public TemplateCatalogException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
