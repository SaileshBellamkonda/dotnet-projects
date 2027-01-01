// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Metadata;

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// A handler parameter that holds the request body, read and bound as input from an untrusted sender.
/// </summary>
/// <remarks>
/// When the body cannot be read or bound, the handler does not run and the client receives problem details.
/// </remarks>
/// <typeparam name="T">The type of the body.</typeparam>
[SuppressMessage("Design", "CA1000:Do not declare static members on generic types", Justification = "Minimal APIs look for these members on the parameter type.")]
[SuppressMessage("Design", "RCS1158:Static member in generic type should use a type parameter", Justification = "Minimal APIs look for these members on the parameter type.")]
public sealed class LodeBody<T> : IBindableFromHttpContext<LodeBody<T>>, IEndpointParameterMetadataProvider, ILodeBody
{
	private LodeBody(T? value, IReadOnlyList<LodeDiagnostic> diagnostics, IResult? failure)
	{
		Value = value;
		Diagnostics = diagnostics;
		Failure = failure;
	}

	/// <summary>Gets the bound value.</summary>
	/// <value>The value.</value>
	/// <exception cref="InvalidOperationException">Thrown when the body was not bound.</exception>
	[AllowNull]
	public T Value
		// Without a failure the value was bound.
		=> Failure is null ? field! : throw new InvalidOperationException("The request body was not bound.");

	/// <summary>Gets the warnings of the read, such as <c>GBLD0515</c>.</summary>
	/// <value>The diagnostics.</value>
	public IReadOnlyList<LodeDiagnostic> Diagnostics { get; }

	internal IResult? Failure { get; }

	IResult? ILodeBody.Failure => Failure;

	/// <summary>Reads and binds the body of a request.</summary>
	/// <param name="context">The request.</param>
	/// <param name="parameter">The parameter of the handler.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the body, which may hold a failure in place of a value.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <see langword="null"/>.</exception>
	public static ValueTask<LodeBody<T>?> BindAsync(HttpContext context, ParameterInfo parameter)
	{
		ArgumentNullException.ThrowIfNull(context);
		return ReadAsync(context, context.RequestAborted);
	}

	private static async ValueTask<LodeBody<T>?> ReadAsync(HttpContext context, CancellationToken cancellationToken)
	{
		LodeRequest read = await LodeRequest.ReadAsync(context, typeof(T), cancellationToken).ConfigureAwait(false);
		return new LodeBody<T>(read.Succeeded ? (T?)read.Value : default, read.Diagnostics, read.Failure);
	}

	/// <summary>Keeps the handler of an endpoint from running when a body was not bound.</summary>
	/// <param name="parameter">The parameter.</param>
	/// <param name="builder">The endpoint.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	public static void PopulateMetadata(ParameterInfo parameter, EndpointBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		builder.FilterFactories.Add(static (_, next) => async invocation =>
		{
			foreach (object? argument in invocation.Arguments)
			{
				if (argument is ILodeBody { Failure: { } failure })
				{
					return failure;
				}
			}

			return await next(invocation).ConfigureAwait(false);
		});
	}
}
