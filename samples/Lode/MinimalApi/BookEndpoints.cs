// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.Net.Http.Headers;

namespace GoldBull.Lode.Sample.MinimalApi;

/// <summary>
/// The endpoints of the book API.
/// </summary>
internal static class BookEndpoints
{
	private const string LODE = "application/vnd.goldbull.lode";

	private const string JSON = "application/json";

	/// <summary>Maps <c>GET /books/{id}</c> and <c>POST /books</c> over an in-memory store.</summary>
	/// <param name="routes">Where to map the endpoints.</param>
	public static void MapBooks(this IEndpointRouteBuilder routes)
	{
		ConcurrentDictionary<int, Book> books = new()
		{
			[1] = new Book(1, "Dune", new DateOnly(1965, 8, 1), ["fiction", "classic"]),
		};

		routes.MapGet("/books/{id:int}", (int id, HttpRequest request) => books.TryGetValue(id, out Book? book)
			? Write(request, book, StatusCodes.Status200OK)
			: Results.Problem($"There is no book {id}.", statusCode: StatusCodes.Status404NotFound));

		// The same route twice: the Content-Type of a request picks the one that reads it, and any other type is refused with 415.
		// LodeBody<T> answers a body that it cannot read or bind with problem details that carry the Lode diagnostics.
		routes.MapPost("/books", (LodeBody<Book> body, HttpRequest request) => Add(books, body.Value, request))
			.Accepts<Book>(LODE);
		routes.MapPost("/books", (Book book, HttpRequest request) => Add(books, book, request));
	}

	private static IResult Add(ConcurrentDictionary<int, Book> books, Book book, HttpRequest request)
		=> books.TryAdd(book.Id, book)
			? Write(request, book, StatusCodes.Status201Created)
			: Results.Problem($"Book {book.Id} exists already.", statusCode: StatusCodes.Status409Conflict);

	// JSON when the client asks for it; otherwise Lode, which answers 406 when Accept allows no Lode type.
	// Quality values are not weighed here, to keep the sample short.
	private static IResult Write(HttpRequest request, Book book, int statusCode)
		=> request.GetTypedHeaders().Accept.Any(static type => type.MediaType.Equals(JSON, StringComparison.OrdinalIgnoreCase))
			? Results.Json(book, statusCode: statusCode)
			: LodeResults.Create(book, statusCode);
}
