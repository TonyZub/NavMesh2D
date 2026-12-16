// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Unit tests for TraversalStateMachine lifecycle, token barrier, atomic cancel, and timeout.

using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Traversal;

namespace PlatformNavigation2D.Tests.EditMode.Traversal
{
    /// <summary>
    /// Pure EditMode tests validating <see cref="TraversalStateMachine"/> transition invariants,
    /// double-completion prevention, atomic mid-execution cancellation, and timeout behavior (see ADR-006).
    /// </summary>
    [TestFixture]
    public sealed class TraversalStateMachineTests
    {
        private TraversalStateMachine _stateMachine;
        private TraversalSegment _jumpSegment;

        [SetUp]
        public void SetUp()
        {
            _stateMachine = new TraversalStateMachine();
            _jumpSegment = new TraversalSegment(
                index: 0,
                kind: TraversalKind.Jump,
                linkId: 0,
                executorId: 0,
                areaId: 0,
                startPosition: new Vector2(0f, 0f),
                endPosition: new Vector2(3f, 1f),
                startNormal: Vector2.up,
                endNormal: Vector2.up,
                startSpanId: 0,
                endSpanId: 1,
                length: Vector2.Distance(new Vector2(0f, 0f), new Vector2(3f, 1f)));
        }

        [Test]
        public void StateMachine_NormalLifecycle_TransitionsPendingApproachingExecutingCompletedOnce()
        {
            Assert.That(_stateMachine.State, Is.EqualTo(TraversalState.Idle));
            Assert.That(_stateMachine.IsActive, Is.False);

            _stateMachine.QueueSegment(_jumpSegment, timeoutSeconds: 3f);
            Assert.That(_stateMachine.State, Is.EqualTo(TraversalState.Pending));
            Assert.That(_stateMachine.IsActive, Is.True);

            // Far from StartPosition -> transitions to Approaching without allocating token.
            bool startedFar = _stateMachine.StepApproach(new Vector2(-2f, 0f), arrivalRadius: 0.15f, out ActiveTraversalInfo farInfo);
            Assert.That(startedFar, Is.False);
            Assert.That(farInfo.ExecutionToken, Is.EqualTo(0));
            Assert.That(_stateMachine.State, Is.EqualTo(TraversalState.Approaching));

            // Within arrivalRadius -> transitions to Executing with monotonic token > 0.
            bool startedClose = _stateMachine.StepApproach(new Vector2(-0.05f, 0f), arrivalRadius: 0.15f, out ActiveTraversalInfo startedInfo);
            Assert.That(startedClose, Is.True);
            Assert.That(_stateMachine.State, Is.EqualTo(TraversalState.Executing));
            Assert.That(startedInfo.ExecutionToken, Is.GreaterThan(0));
            Assert.That(_stateMachine.ActiveToken, Is.EqualTo(startedInfo.ExecutionToken));

            // Valid completion succeeds strictly once.
            Assert.That(_stateMachine.TryComplete(startedInfo.ExecutionToken, out ActiveTraversalInfo completed), Is.True);
            Assert.That(_stateMachine.State, Is.EqualTo(TraversalState.Completed));
            Assert.That(completed.State, Is.EqualTo(TraversalState.Completed));
            Assert.That(_stateMachine.ActiveToken, Is.EqualTo(0));

            // Duplicate completion or late failure with the same token is a strict no-op.
            Assert.That(_stateMachine.TryComplete(startedInfo.ExecutionToken), Is.False);
            Assert.That(_stateMachine.TryFail(startedInfo.ExecutionToken), Is.False);
            Assert.That(_stateMachine.State, Is.EqualTo(TraversalState.Completed));
        }

        [Test]
        public void StateMachine_AtomicCancelDuringExecuting_InvalidatesTokenAndBlocksLateCompletion()
        {
            _stateMachine.QueueSegment(_jumpSegment, timeoutSeconds: 5f);
            Assert.That(_stateMachine.StepApproach(Vector2.zero, 0.2f, out ActiveTraversalInfo started), Is.True);
            int originalToken = started.ExecutionToken;

            bool cancelled = _stateMachine.Cancel(out bool wasExecuting, out ActiveTraversalInfo cancelledInfo);

            Assert.That(cancelled, Is.True);
            Assert.That(wasExecuting, Is.True);
            Assert.That(cancelledInfo.ExecutionToken, Is.EqualTo(originalToken));
            Assert.That(cancelledInfo.State, Is.EqualTo(TraversalState.Cancelled));
            Assert.That(_stateMachine.State, Is.EqualTo(TraversalState.Cancelled));
            Assert.That(_stateMachine.ActiveToken, Is.EqualTo(0));

            // Late adapter callbacks with the cancelled token must never trigger Completed or Failed.
            Assert.That(_stateMachine.TryComplete(originalToken), Is.False);
            Assert.That(_stateMachine.TryFail(originalToken), Is.False);
            Assert.That(_stateMachine.Cancel(out _, out ActiveTraversalInfo _), Is.False);

            // Re-queuing produces a strictly higher ExecutionToken.
            _stateMachine.QueueSegment(_jumpSegment, timeoutSeconds: 5f);
            Assert.That(_stateMachine.StepApproach(Vector2.zero, 0.2f, out ActiveTraversalInfo restarted), Is.True);
            Assert.That(restarted.ExecutionToken, Is.GreaterThan(originalToken));
            Assert.That(_stateMachine.TryComplete(originalToken), Is.False);
            Assert.That(_stateMachine.TryComplete(restarted.ExecutionToken), Is.True);
        }

        [Test]
        public void StateMachine_ExecutingTimeout_TransitionsToTimedOutAndInvalidatesToken()
        {
            _stateMachine.QueueSegment(_jumpSegment, timeoutSeconds: 1.0f);
            Assert.That(_stateMachine.StepApproach(Vector2.zero, 0.2f, out ActiveTraversalInfo started), Is.True);

            Assert.That(_stateMachine.TickExecuting(0.4f, out _), Is.False);
            Assert.That(_stateMachine.State, Is.EqualTo(TraversalState.Executing));

            Assert.That(_stateMachine.TickExecuting(0.65f, out ActiveTraversalInfo timedOut), Is.True);
            Assert.That(_stateMachine.State, Is.EqualTo(TraversalState.TimedOut));
            Assert.That(timedOut.ExecutionToken, Is.EqualTo(started.ExecutionToken));
            Assert.That(timedOut.State, Is.EqualTo(TraversalState.TimedOut));

            // Stale token rejected after timeout.
            Assert.That(_stateMachine.TryComplete(started.ExecutionToken), Is.False);
            Assert.That(_stateMachine.TryFail(started.ExecutionToken), Is.False);
        }
    }
}
