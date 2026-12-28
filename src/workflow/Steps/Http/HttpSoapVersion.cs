// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Http;

/// <summary>The SOAP version of a request.</summary>
public enum HttpSoapVersion
{
	/// <summary>SOAP 1.1: <c>text/xml</c>, with the action in the <c>SOAPAction</c> header.</summary>
	Soap11 = 0,

	/// <summary>SOAP 1.2: <c>application/soap+xml</c>, with the action as a parameter of the content type.</summary>
	Soap12 = 1,
}
