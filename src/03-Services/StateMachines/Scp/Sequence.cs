using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.Infrastructure;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;

namespace BlackThunder.UniEngine.StateMachines.Scp
{
    /// <summary>
    /// What a sequence does while none of its clips is running.
    /// </summary>
    public enum IdlePolicy
    {
        /// <summary>It ends.</summary>
        Complete,
        /// <summary>It waits until a check opens another clip or meets an exit.</summary>
        Wait,
    }

    /// <summary>
    /// Plays clips, each of them as soon as its condition is met by the tokens of the clips that have ended.
    /// </summary>
    /// <remarks>
    /// All conditions are checked in the same way at the start, whenever a token arrives, and when somebody asks for
    /// it. A clip that has ended starts again only by a condition with 'Replay', and only with a token that is not
    /// older than its own last one.
    /// </remarks>
    public class Sequence
    {
        // Front --------------------
        /// <summary>
        /// Names the sequence in an exported state, so that another sequence does not go on from it. It may be empty,
        /// and then nothing is compared.
        /// </summary>
        public string Id { get; init; }
        /// <summary>
        /// The values that all clips share, also those of sequences inside clips. Null before the first start.
        /// </summary>
        public PropertyBag Blackboard { get; private set; }
        /// <summary>
        /// The result of the token that met an exit, or null if the sequence has not ended by an exit.
        /// </summary>
        public object Result { get; private set; }
        public IdlePolicy IdlePolicy { get; private set; } = IdlePolicy.Complete;

        public event Action Started;
        public event Action<bool> Stopped;
        /// <summary>
        /// Tells everything that happens here and in the sequences inside clips, for a <see cref="SequenceLog"/>. It is
        /// only for writing it down: the sequence is just calling its clips, or is stopping them. A listener that
        /// fails never stops the sequence. If no <see cref="ExceptionHandler"/> is set, its error goes to the log of
        /// the program.
        /// </summary>
        public event Action<SequenceEvent> Occurred;

        // Internal --------------------
        // Registration
        private readonly List<Entry> _initiators = new();
        private readonly List<Entry> _followers = new();
        private readonly List<PlayCondition> _exits = new();
        private readonly Dictionary<string, IClip> _clips = new();

        // Run
        private readonly List<Running> _runnings = new();
        private readonly List<ClipToken> _tokens = new();
        private int _lastTokenId;
        // Counted and told by the outermost sequence only
        private int _eventCount;
        private readonly Queue<(Sequence Teller, SequenceEvent Event)> _untold = new();
        private bool _isTelling;
        // Set once it is told how all clips that were running have come to their end.
        private bool _isClosed;
        // The sequence with the clip that plays this one, or null
        private Sequence _outer;

        internal bool IsActive { get; private set; } = false;
        private bool _succeeded;
        private bool _exited;
        // The one that was met, or null
        private PlayCondition _exit;
        // Set while clips are being called, which may call the sequence back.
        private bool _isBusy;
        private bool _checkRequested;

        private readonly struct Entry
        {
            public readonly PlayCondition Condition;
            public readonly IClip Clip;

            public Entry(PlayCondition condition, IClip clip) => (Condition, Clip) = (condition, clip);
        }

        private readonly struct Running
        {
            public readonly IClip Clip;
            public readonly IReadOnlyList<ClipToken> Befores;

            public Running(IClip clip, IReadOnlyList<ClipToken> befores) => (Clip, Befores) = (clip, befores);
        }


        // Content --------------------
        // Registration
        public Sequence() { }
        public Sequence(Action started = null, Action<bool> stopped = null)
        {
            Started += started;
            Stopped += stopped;
        }

        public Sequence Add(IClip clip)
        {
            Register(clip);
            _initiators.Add(new Entry(new PlayCondition(), clip));

            return this;
        }

        public Sequence Add(TokenCondition condition, IClip clip)
        {
            if (condition == null)
                Add(clip);
            else
                Add(new PlayCondition(condition), clip);

            return this;
        }
        public Sequence Add(PlayCondition condition, IClip clip)
        {
            if (condition == null)
            {
                Add(clip);
                return this;
            }

            Register(clip);
            _followers.Add(new Entry(condition, clip));

            return this;
        }

        public Sequence AddAfter(IClip before, IClip clip)
        {
            if (before == null)
                Add(clip);
            else
                Add(new TokenCondition(before), clip);

            return this;
        }

        /// <summary>
        /// Ends the sequence once the condition is met. The result of the token that met it, the first one if there
        /// are several, becomes the result.
        /// </summary>
        public Sequence AddExit(TokenCondition condition) =>
            AddExit(new PlayCondition(condition ?? throw new ArgumentNullException(nameof(condition))));
        public Sequence AddExit(PlayCondition condition)
        {
            if (condition == null)
                throw new ArgumentNullException(nameof(condition));

            ThrowIfActive();
            _exits.Add(condition);

            return this;
        }

        public Sequence SetIdlePolicy(IdlePolicy idlePolicy)
        {
            ThrowIfActive();
            IdlePolicy = idlePolicy;

            return this;
        }

        private void Register(IClip clip)
        {
            if (clip == null)
                throw new ArgumentNullException(nameof(clip));

            ThrowIfActive();
            if (string.IsNullOrEmpty(clip.Id)) return;

            if (_clips.TryGetValue(clip.Id, out var existing) && existing != clip)
                throw new ArgumentException($"Another clip already has the id '{clip.Id}'.", nameof(clip));

            _clips[clip.Id] = clip;
        }

        private void ThrowIfActive()
        {
            if (IsActive)
                throw new InvalidOperationException(
                    "Cannot modify sequence while it is active.");
        }

        // Play
        /// <param name="state">
        /// What 'Export' gave in an earlier run, or null to start from the beginning. The clips that were running are
        /// started again, and clips that have been added since then start if their conditions are met.
        /// </param>
        /// <param name="blackboard">
        /// The values that the clips share, or null for an empty blackboard. That of the state goes before it.
        /// </param>
        public bool Start(SequenceState state = null, PropertyBag blackboard = null) =>
            StartWith(state?.Blackboard ?? blackboard ?? new(), state);

        /// <summary>
        /// Starts with this blackboard in any case, whichever one the state has. The outer sequence is the one with the
        /// clip that plays this one, or null.
        /// </summary>
        internal bool StartWith(PropertyBag blackboard, SequenceState state, Sequence outer = null)
        {
            // Between the last events of a run, nothing of the next one may stand.
            if (IsActive || _isBusy || _isTelling)
            {
                Log.Write(
                    "This sequence has already been started.", LogLevel.Warning);

                return false;
            }

            Blackboard = blackboard;
            Result = null;

            _succeeded = false;
            _exited = false;
            _checkRequested = false;
            _lastTokenId = 0;
            _eventCount = 0;
            (_exit, _outer) = (null, outer);
            _isClosed = false;
            IsActive = true;

            _isBusy = true;
            try
            {
                if (state != null) Restore(state);
                CheckConditions();
            }
            catch (Exception ex)
            {
                Fail(ex);
                return false;
            }
            finally
            {
                _isBusy = false;
            }

            if (!IsActive) return false;
            Started?.SafeInvoke();

            return true;
        }

        public void Update(float deltaTime) => Update(deltaTime, out _);
        public bool Update(float deltaTime, out bool succeeded)
        {
            if (_isBusy)
                throw new InvalidOperationException("Cannot update a sequence from its own clips.");

            succeeded = false;
            if (!IsActive && !Start()) return false;

            _isBusy = true;
            try
            {
                // Clips that start during this update get their first time with the next one.
                var rest = _runnings.Count;
                RunRequestedCheck();

                if (IsActive && !_exited && (_runnings.Count > 0 || IdlePolicy == IdlePolicy.Wait))
                {
                    for (int i = 0; rest > 0 && IsActive && !_exited; rest--)
                    {
                        // A clip that has been stopped from outside only has its token left to collect.
                        var clip = _runnings[i].Clip;
                        if (clip.IsPlaying) clip.Update(deltaTime);
                        if (!IsActive) break;

                        if (TryCollect(i)) CheckConditions();
                        else i++;
                    }

                    RunRequestedCheck();
                    return IsActive;
                }
            }
            catch (Exception ex)
            {
                Fail(ex);
                return false;
            }
            finally
            {
                _isBusy = false;
            }

            if (!IsActive) return false;

            _succeeded = succeeded = true;
            Stop();

            return false;
        }

        /// <summary>
        /// Checks all conditions again, also those of running sequence clips. Call it when the answer of a predicate
        /// may have changed. A call from a clip is carried out at the end of the current update.
        /// </summary>
        public void Check()
        {
            if (!IsActive) return;

            if (_isBusy)
            {
                _checkRequested = true;
                return;
            }

            _isBusy = true;
            try
            {
                CheckConditions();
            }
            catch (Exception ex)
            {
                Fail(ex);
            }
            finally
            {
                _isBusy = false;
            }
        }

        public void Stop()
        {
            if (!IsActive) return;
            IsActive = false;

            if (!_succeeded) Result = null;
            _tokens.Clear();
            StopClips();
            if (_succeeded) Tell(Id, SequenceEventKind.Exited, null, _exit, Result);

            Stopped?.SafeInvoke(_succeeded);
        }

        private void RunRequestedCheck()
        {
            if (!_checkRequested || !IsActive) return;
            _checkRequested = false;

            CheckConditions();
        }

        private void CheckConditions()
        {
            for (int i = 0; i < _runnings.Count && IsActive; i++)
                _runnings[i].Clip.Check();

            if (!IsActive || _exited) return;

            foreach (var exit in _exits)
            {
                if (!exit.CanPlay(_tokens, out var hits)) continue;

                // The end is told by the next update, as when no clip is left.
                Result = hits.Count > 0 ? hits[0].Result : null;
                _exited = true;
                _exit = exit;
                StopClips();

                return;
            }

            foreach (var entry in _initiators) TryOpen(entry);
            foreach (var entry in _followers) TryOpen(entry);
        }

        private void TryOpen(Entry entry)
        {
            var clip = entry.Clip;

            if (!IsActive || clip.IsPlaying || _runnings.Exists(running => running.Clip == clip)) return;
            if (!entry.Condition.CanPlay(_tokens, out var hits)) return;

            var last = _tokens.FindLastIndex(token => token.Clip == clip);
            if (last >= 0
                && !(entry.Condition.Replay && hits.Any(hit => _tokens.IndexOf(hit, last) >= 0)))
            {
                return;
            }

            // What an earlier run has left would look like the end of this one.
            clip.TryGetToken(out _);
            _runnings.Add(new Running(clip, hits));
            Tell(Id, SequenceEventKind.Opened, clip.Id, entry.Condition);
            // Whoever hears of it may have stopped the sequence.
            if (IsActive) StartClip(clip, hits);
        }

        private void StartClip(IClip clip, IReadOnlyList<ClipToken> befores, object state = null)
        {
            if (clip is SequenceClip inner) inner.Outer = this;
            clip.Start(Blackboard, befores, state);
        }

        private bool TryCollect(int index)
        {
            if (!_runnings[index].Clip.TryGetToken(out var token)) return false;

            _runnings.RemoveAt(index);
            _tokens.Add(token.With(++_lastTokenId, null, true));
            Tell(Id, SequenceEventKind.Ended, token.Clip.Id, null, token.Result);

            return true;
        }

        private void StopClips()
        {
            // All of it is told before the first clip is stopped, since that may stop or start any sequence.
            CloseClips();
            TellNoted();

            var runnings = _runnings.ToArray();
            _runnings.Clear();
            ExceptionDispatchInfo failure = null;

            foreach (var running in runnings)
            {
                try
                {
                    if (running.Clip.IsPlaying) running.Clip.Stop();
                }
                catch (Exception ex)
                {
                    // The other clips are stopped all the same.
                    failure ??= ExceptionDispatchInfo.Capture(ex);
                }
            }

            failure?.Throw();
        }

        /// <summary>Notes the end of all running clips, from the inside to the outside.</summary>
        private void CloseClips()
        {
            if (_isClosed) return;
            _isClosed = true;

            foreach (var running in _runnings)
            {
                // It may have ended just before, without its token being collected.
                if (!running.Clip.IsPlaying && running.Clip.TryGetToken(out var token))
                {
                    Note(Id, SequenceEventKind.Ended, running.Clip.Id, null, token.Result);
                    continue;
                }

                if (running.Clip is SequenceClip { IsPlaying: true, Sequence: { IsActive: true } } inner)
                    inner.Sequence.CloseClips();

                Note(Id, SequenceEventKind.Stopped, running.Clip.Id);
            }
        }

        private void Tell(
            string sequenceId, SequenceEventKind kind, string clipId,
            PlayCondition condition = null, object result = null)
        {
            Note(sequenceId, kind, clipId, condition, result);
            TellNoted();
        }

        /// <summary>Gives the event the next number of the outermost sequence. 'TellNoted' tells it.</summary>
        private void Note(
            string sequenceId, SequenceEventKind kind, string clipId,
            PlayCondition condition = null, object result = null)
        {
            var outermost = FindOutermost();
            var occurred = new SequenceEvent
            {
                No = ++outermost._eventCount,
                Kind = kind,
                SequenceId = sequenceId,
                ClipId = clipId,
                ConditionId = condition?.Id,
                Result = result,
            };

            outermost._untold.Enqueue((this, occurred));
        }

        /// <summary>Tells whoever listens to the sequences where it happened, or to those around them.</summary>
        private void TellNoted()
        {
            var outermost = FindOutermost();

            // An event that follows from a listener waits until all of them have heard of the last one.
            if (outermost._isTelling) return;

            outermost._isTelling = true;
            while (outermost._untold.TryDequeue(out var next))
                for (var each = next.Teller; each != null; each = each._outer) each.CallListeners(next.Event);
            outermost._isTelling = false;
        }

        private Sequence FindOutermost()
        {
            var outermost = this;
            while (outermost._outer != null) outermost = outermost._outer;

            return outermost;
        }

        private void CallListeners(SequenceEvent occurred)
        {
            if (Occurred == null) return;

            foreach (Action<SequenceEvent> listener in Occurred.GetInvocationList())
            {
                try
                {
                    listener(occurred);
                }
                catch (Exception ex)
                {
                    Report(ex);
                }
            }

            // Without a handler the error is thrown again, but play does not depend on what is written down.
            void Report(Exception error)
            {
                try
                {
                    ExceptionHandler.Report(error);
                }
                catch (Exception unhandled)
                {
                    try
                    {
                        Log.Write($"The event {occurred.No} could not be written down. {unhandled}", LogLevel.Error);
                    }
                    catch
                    {
                        // Nobody is left who could be told.
                    }
                }
            }
        }

        private void Fail(Exception exception)
        {
            // Whoever hears of the end may start the sequence again.
            _isBusy = false;

            Stop();
            ExceptionHandler.Report(exception);
        }

        // State
        /// <summary>
        /// Gives a state from which 'Start' goes on. Every clip that has ended or is running needs an id.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// The sequence is not active, is just calling its clips, was stopped meanwhile, or a clip has no id.
        /// </exception>
        public SequenceState Export()
        {
            if (!IsActive || _isBusy)
                throw new InvalidOperationException(
                    "A sequence can be exported only while it is active, and not from its own clips.");

            _isBusy = true;
            try
            {
                // A clip that was stopped from outside counts as ended. What follows it starts with the next update.
                for (int i = 0; i < _runnings.Count;)
                {
                    if (TryCollect(i)) _checkRequested = true;
                    else i++;
                }

                var state = new SequenceState
                {
                    SequenceId = Id,
                    Blackboard = Blackboard,

                    RunningClips = _runnings
                        .Select(running => new ClipState
                        {
                            ClipId = GetId(running.Clip),
                            Befores = running.Befores.Select(before => before.Id).ToList(),
                            State = running.Clip.Export(),
                        })
                        .ToList(),

                    Tokens = _tokens
                        .Select(token => new TokenState
                        {
                            Id = token.Id,
                            ClipId = GetId(token.Clip),
                            Result = token.Result,
                        })
                        .ToList(),
                };

                // The sequences inside clips may have told something until now.
                state.EventCount = _eventCount;

                // An empty state must not take the place of the progress.
                return IsActive ? state : throw new InvalidOperationException(
                    "The sequence was stopped while it was being exported.");
            }
            finally
            {
                _isBusy = false;
            }

            string GetId(IClip clip) =>
                !string.IsNullOrEmpty(clip.Id) ? clip.Id : throw new InvalidOperationException(
                    "A clip without an id has ended or is running, so the sequence cannot be exported.");
        }

        private void Restore(SequenceState state)
        {
            if (!string.IsNullOrEmpty(Id) && !string.IsNullOrEmpty(state.SequenceId) && state.SequenceId != Id)
                throw new ArgumentException(
                    $"The state is that of the sequence '{state.SequenceId}', not of '{Id}'.", nameof(state));

            if (state.EventCount < 0)
                throw new ArgumentException("The number of events in the state is below 0.", nameof(state));
            _eventCount = state.EventCount;

            // A token whose clip is gone stays here as null, since running clips may still refer to it.
            var tokens = new Dictionary<int, ClipToken>();
            foreach (var token in state.Tokens)
            {
                if (token.Id < 1)
                    throw new ArgumentException(
                        $"The id of a token of the clip '{token.ClipId}' is not above 0.", nameof(state));

                var restored = TryFind(token.ClipId, out var clip) ? new ClipToken(clip, token.Result, token.Id) : null;
                if (!tokens.TryAdd(token.Id, restored))
                    throw new ArgumentException($"The state has two tokens with the id {token.Id}.", nameof(state));

                if (restored != null) _tokens.Add(restored);
                _lastTokenId = Math.Max(_lastTokenId, token.Id);
            }

            foreach (var running in state.RunningClips)
            {
                if (!IsActive) return;
                if (!TryFind(running.ClipId, out var clip))
                {
                    TellStopped(state.SequenceId, running);
                    continue;
                }

                var befores = running.Befores
                    .Select(id => tokens.TryGetValue(id, out var token) ? token : throw new ArgumentException(
                        $"The clip '{running.ClipId}' was started with the token {id}, which is not in the state.",
                        nameof(state)))
                    .Where(token => token != null)
                    .ToList();

                // The clip goes on, but not with the sequence that it had.
                if (clip is not SequenceClip) TellInnerStopped(running);

                _runnings.Add(new Running(clip, befores));
                StartClip(clip, befores, running.State);
            }

            // It was opened, but nothing is left that could end it.
            void TellStopped(string sequenceId, ClipState running)
            {
                TellInnerStopped(running);
                Tell(sequenceId, SequenceEventKind.Stopped, running.ClipId);
            }

            // A sequence that counted for itself, in a clip of the domain, has not told anything here.
            void TellInnerStopped(ClipState running)
            {
                if (running.State is SequenceState { EventCount: 0 } inner)
                    foreach (var each in inner.RunningClips) TellStopped(inner.SequenceId, each);
            }

            bool TryFind(string id, out IClip clip)
            {
                if (_clips.TryGetValue(id, out clip)) return true;

                Log.Write($"The clip '{id}' of the state is not in the sequence, and is left out.", LogLevel.Warning);
                return false;
            }
        }
    }
}
