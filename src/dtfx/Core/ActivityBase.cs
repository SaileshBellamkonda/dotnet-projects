// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Provides an abstract base class for Durable Task Framework activities with strongly-typed input and result models.
/// </summary>
/// <typeparam name="TInput">The input type for the activity, must inherit from <see cref="BaseInput"/>.</typeparam>
/// <typeparam name="TResult">The result type for the activity, must inherit from <see cref="BaseResult"/>.</typeparam>
/// <remarks>
/// <para>
/// This class establishes standardized patterns for activity implementation by providing common functionality
/// for JSON data conversion. All activities in the solution should inherit from this base class to ensure
/// consistent serialization behavior across the DTFx runtime.
/// </para>
/// <para>
/// The class uses <see cref="TypelessJsonDataConverter"/> for flexible object serialization that is compatible
/// with DTFx runtime requirements. This converter writes no .NET type information (it never emits <c>$type</c>), so payloads
/// are matched to types by property name only. That keeps them independent of CLR type and assembly names, which suits
/// long-running workflows that may span multiple application versions, but a polymorphic member is deserialized as its declared type only.
/// </para>
/// </remarks>
/// <seealso cref="BaseInput"/>
/// <seealso cref="BaseResult"/>
/// <seealso cref="AsyncTaskActivity{TInput, TResult}"/>
public abstract class ActivityBase<TInput, TResult> : AsyncTaskActivity<TInput, TResult>
	where TInput : BaseInput
	where TResult : BaseResult
{
	/// <inheritdoc/>
	protected ActivityBase() => DataConverter = new TypelessJsonDataConverter();
}
