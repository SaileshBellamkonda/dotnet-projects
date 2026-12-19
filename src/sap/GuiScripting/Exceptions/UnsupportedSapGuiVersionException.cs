// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Exceptions;

/// <summary>
/// The error raised when the attached SAP GUI release is outside the configured range of supported releases.
/// </summary>
/// <remarks>
/// <para>
/// The connector never automates a release it has not been validated against, because silent mis-automation is worse than a failure. Widen
/// <see cref="SapGuiScriptingOptions.SupportedVersions"/> only after the integration suite passes on the new release.
/// </para>
/// </remarks>
public class UnsupportedSapGuiVersionException : SapGuiException
{
	/// <summary>Initializes a new instance of the <see cref="UnsupportedSapGuiVersionException"/> class.</summary>
	public UnsupportedSapGuiVersionException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="UnsupportedSapGuiVersionException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public UnsupportedSapGuiVersionException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="UnsupportedSapGuiVersionException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public UnsupportedSapGuiVersionException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>
	/// Gets the release that was read from SAP GUI.
	/// </summary>
	/// <value>The attached release; the default value when the exception was created without one.</value>
	public SapGuiVersion Version { get; init; }

	/// <summary>
	/// Gets the releases that were supported when the error occurred.
	/// </summary>
	/// <value>The supported range; the default value when the exception was created without one.</value>
	public SapGuiVersionRange SupportedVersions { get; init; }
}
