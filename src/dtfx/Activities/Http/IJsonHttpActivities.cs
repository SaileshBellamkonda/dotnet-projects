// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// Defines JSON-based HTTP activity methods for DTFx orchestrations.
/// </summary>
/// <remarks>
/// Provides GET, POST, PUT, PATCH, and DELETE operations for REST API integration. All methods are versioned and support custom headers, query parameters, and JSON payloads.
/// </remarks>
/// <seealso cref="JsonHttpRequestV1"/>
/// <seealso cref="JsonHttpResponseV1"/>
/// <seealso href="https://github.com/Azure/durabletask">Durable Task Framework documentation</seealso>
public interface IJsonHttpActivities
{
	/// <summary>
	/// Performs an HTTP GET request with JSON handling.
	/// </summary>
	/// <param name="request">The HTTP request configuration including URL, headers, and query parameters.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a <see cref="JsonHttpResponseV1"/> containing the HTTP response data.
	/// </returns>
	[Activity(Name = "JsonHttpGet", Version = "V1")]
	Task<JsonHttpResponseV1> GetV1Async(JsonHttpRequestV1 request);

	/// <summary>
	/// Performs an HTTP POST request with JSON handling.
	/// </summary>
	/// <param name="request">The HTTP request configuration including URL, headers, body, and query parameters.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a <see cref="JsonHttpResponseV1"/> containing the HTTP response data.
	/// </returns>
	[Activity(Name = "JsonHttpPost", Version = "V1")]
	Task<JsonHttpResponseV1> PostV1Async(JsonHttpRequestV1 request);

	/// <summary>
	/// Performs an HTTP PUT request with JSON handling.
	/// </summary>
	/// <param name="request">The HTTP request configuration including URL, headers, body, and query parameters.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a <see cref="JsonHttpResponseV1"/> containing the HTTP response data.
	/// </returns>
	[Activity(Name = "JsonHttpPut", Version = "V1")]
	Task<JsonHttpResponseV1> PutV1Async(JsonHttpRequestV1 request);

	/// <summary>
	/// Performs an HTTP PATCH request with JSON handling.
	/// </summary>
	/// <param name="request">The HTTP request configuration including URL, headers, body, and query parameters.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a <see cref="JsonHttpResponseV1"/> containing the HTTP response data.
	/// </returns>
	[Activity(Name = "JsonHttpPatch", Version = "V1")]
	Task<JsonHttpResponseV1> PatchV1Async(JsonHttpRequestV1 request);

	/// <summary>
	/// Performs an HTTP DELETE request with JSON handling.
	/// </summary>
	/// <param name="request">The HTTP request configuration including URL, headers, and query parameters.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a <see cref="JsonHttpResponseV1"/> containing the HTTP response data.
	/// </returns>
	[Activity(Name = "JsonHttpDelete", Version = "V1")]
	Task<JsonHttpResponseV1> DeleteV1Async(JsonHttpRequestV1 request);
}
