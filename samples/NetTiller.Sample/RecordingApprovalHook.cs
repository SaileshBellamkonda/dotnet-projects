// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// An approval hook that allows every operation and records its kind, which a host adds with <see cref="SampleScopeBuilderExtensions.AddSampleApprovalHook"/>.
/// </summary>
/// <remarks>
/// <para>
/// The client asks every hook, in registration order, before an operation takes a lease or opens a connection; the first hook that denies stops the operation, and a hook that throws or does not answer in time denies it.
/// A real hook asks a person or a change system and answers when it has an answer; this one answers at once, so it costs the operation nothing. The host or the test that adds the hook holds the instance, which is how it reads back
/// the kinds it was asked about.
/// </para>
/// </remarks>
public sealed class RecordingApprovalHook : IApprovalHook
{
	private readonly Lock _sync = new();

	private readonly List<DeviceOperationKind> _kinds = [];

	/// <summary>Gets the kinds of the operations the hook was asked about.</summary>
	/// <value>A copy of the list, in the order the operations asked.</value>
	public IReadOnlyList<DeviceOperationKind> Kinds
	{
		get
		{
			lock (_sync)
			{
				return [.. _kinds];
			}
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	public ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		lock (_sync)
		{
			_kinds.Add(context.Kind);
		}

		return ValueTask.FromResult(ApprovalDecision.Allow());
	}
}
