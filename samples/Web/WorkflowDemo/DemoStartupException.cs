// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo;

/// <summary>The demo cannot start, and the message alone says why and what to do.</summary>
/// <remarks>The entry point prints the message without a stack trace.</remarks>
internal sealed class DemoStartupException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="DemoStartupException"/> class.</summary>
	public DemoStartupException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DemoStartupException"/> class.</summary>
	/// <param name="message">Why the demo cannot start.</param>
	public DemoStartupException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DemoStartupException"/> class.</summary>
	/// <param name="message">Why the demo cannot start.</param>
	/// <param name="innerException">What failed.</param>
	public DemoStartupException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
