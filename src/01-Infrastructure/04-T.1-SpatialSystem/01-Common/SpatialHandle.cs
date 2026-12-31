using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using BlackThunder.UniEngine.Infrastructure;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public abstract class SpatialHandle : IDisposable
    {
        // Front
        public bool IsDisposed { get; private set; }
        public bool IsValid
        {
            get
            {
                using var scope = SpatialDispatch.Enter();
                if (IsDisposed || _failing) return false;
                if (!OwnerValid) { Dispose(); return false; }

                bool valid;
                try { valid = CheckValidity(); }
                catch (SpatialEngineException) { throw; }
                catch (Exception exception)
                {
                    FailBinding(exception);
                    return !IsDisposed;
                }

                if (!valid) Dispose();
                return !IsDisposed;
            }
        }

        // Control
        protected internal event Action Disposed
        {
            add { ThrowIfInvalid(); _disposed += value; }
            remove => _disposed -= value;
        }

        // Internal
        internal long Order { get; set; }
        private Func<bool> _isValid;
        private Action _release;
        private Action _disposed;
        private bool _failing;


        // Content
        protected SpatialHandle(Func<bool> isValid, Action release = null, Action disposed = null)
        {
            _isValid = isValid ?? throw new ArgumentNullException(nameof(isValid));
            _release = release;
            _disposed = disposed;
        }

        protected void ThrowIfInvalid()
        {
            if (!IsValid) throw new ObjectDisposedException(GetType().Name);
        }

        protected T ReadBinding<T>(Func<T> read) => Read(read, FailBinding);

        // Reads through domain code; its failure ends this handle rather than a binding.
        internal T ReadCallback<T>(Func<T> read) => Read(read, exception => Fail(exception));

        private T Read<T>(Func<T> read, Action<Exception> fail)
        {
            using var scope = SpatialDispatch.Enter();
            ThrowIfInvalid();
            try { return read(); }
            catch (SpatialEngineException) { throw; }
            catch (Exception exception) { fail(exception); }

            const string message = "The failed binding has been removed.";
            throw SpatialDispatch.MarkHandled(IsDisposed
                ? new ObjectDisposedException(GetType().Name, message)
                : new InvalidOperationException(message));
        }

        protected void WriteBinding(Action write)
        {
            ThrowIfInvalid();
            TryRunBinding(write);
        }

        // Values
        internal T ReadValue<T>(ColliderValue<T> value)
        {
            ThrowIfInvalid();
            if (value.IsReserved) return value.Reserved;

            var binding = value.Binding ?? throw NotConnected();
            return ReadBinding(binding.Read);
        }

        internal void WriteValue<T>(ColliderValue<T> value, T next)
        {
            var binding = value.Binding;
            if (binding == null)
            {
                value.Reserve(next);
                return;
            }

            value.Clear();
            WriteBinding(() => binding.Write(next));
        }

        protected static InvalidOperationException NotConnected() =>
            new("The value follows an engine object that is not connected.");

        internal bool TryRunBinding(Action action)
        {
            using var scope = SpatialDispatch.Enter();
            if (!IsValid) return false;

            try { action(); return !IsDisposed; }
            catch (SpatialEngineException) { throw; }
            catch (Exception exception) { FailBinding(exception); return false; }
        }

        // Ends what a failed binding belongs to; by default that is this handle.
        internal virtual void FailBinding(Exception exception) => Fail(exception);

        internal void Fail(Exception exception, params SpatialHandle[] partners)
        {
            if (_failing || SpatialDispatch.IsPropagating(exception))
                ExceptionDispatchInfo.Capture(exception).Throw();
            _failing = true;
            foreach (var partner in partners) partner._failing = true;
            var errors = new List<Exception>();
            var callbacks = new List<Action>();
            ExceptionDispatchInfo failure = null;

            try { SpatialDispatch.Report(exception); }
            catch (Exception reported) { failure = ExceptionDispatchInfo.Capture(reported); }
            finally
            {
                Detach(errors, callbacks);
                foreach (var partner in partners) partner.Detach(errors, callbacks);
                _failing = false;
                foreach (var partner in partners) partner._failing = false;
            }

            if (failure != null) failure.Throw();
            SpatialDispatch.Complete(errors);
            SpatialDispatch.Notify(callbacks);
        }

        public void Dispose()
        {
            using var scope = SpatialDispatch.Enter();
            var errors = new List<Exception>();
            var callbacks = new List<Action>();
            Detach(errors, callbacks);
            SpatialDispatch.Complete(errors);
            SpatialDispatch.Notify(callbacks);
        }

        // Rolls back a construction: no release action and no disposal notification.
        internal void Discard()
        {
            _release = null;
            _disposed = null;
            Dispose();
        }

        internal void Detach(List<Exception> errors, List<Action> callbacks)
        {
            if (IsDisposed) return;
            IsDisposed = true;
            var release = _release;
            var disposed = _disposed;
            _release = null;
            _disposed = null;
            _isValid = null;

            // Finish structural cleanup before a reporting failure can stop notification delivery.
            CollectChildren(errors, callbacks);
            DetachConnections(errors, callbacks);
            SpatialDispatch.Run(OnDispose, errors);
            SpatialDispatch.Run(release, errors);

            if (disposed != null)
            {
                foreach (Action callback in disposed.GetInvocationList()) callbacks.Add(callback);
            }
        }

        protected virtual bool OwnerValid => true;

        // Returns false when the object has ended; overrides may also detach what they observed as lost.
        protected virtual bool CheckValidity() => _isValid();

        internal virtual void CollectChildren(List<Exception> errors, List<Action> callbacks) { }
        internal virtual void DetachConnections(List<Exception> errors, List<Action> callbacks) { }
        protected virtual void OnDispose() { }
    }

    public abstract class SpatialSpace : SpatialHandle
    {
        public new event Action Disposed { add => base.Disposed += value; remove => base.Disposed -= value; }
        private readonly HashSet<SpatialHandle> _handles = new();
        private long _nextOrder;


        protected SpatialSpace(Func<bool> isValid, Action release = null) : base(isValid, release) { }

        internal void Register(SpatialHandle handle)
        {
            ThrowIfInvalid();
            _handles.Add(handle);
            handle.Order = _nextOrder++;
        }

        internal void Unregister(SpatialHandle handle)
        {
            _handles.Remove(handle);
            RemoveRelations(handle);
        }

        protected SpatialHandle[] SnapshotHandles()
        {
            var handles = new SpatialHandle[_handles.Count];
            _handles.CopyTo(handles);
            return handles;
        }

        protected virtual void RemoveRelations(SpatialHandle handle) { }

        internal override void CollectChildren(List<Exception> errors, List<Action> callbacks)
        {
            var handles = SnapshotHandles();
            _handles.Clear();
            foreach (var handle in handles) handle.Detach(errors, callbacks);
        }
    }

    internal static class SpatialDispatch
    {
        [ThreadStatic] private static int _depth;
        [ThreadStatic] private static HashSet<Exception> _propagating;
        [ThreadStatic] private static HashSet<Exception> _handled;

        internal readonly struct Scope : IDisposable
        {
            public void Dispose()
            {
                if (--_depth != 0) return;

                _propagating = null;
                _handled = null;
            }
        }

        public static Scope Enter()
        {
            _depth++;
            return new Scope();
        }

        public static bool IsPropagating(Exception exception) => _propagating?.Contains(exception) == true;

        // Marks an exception that only tells the caller about a failure already reported and excluded.
        public static Exception MarkHandled(Exception exception)
        {
            (_handled ??= new HashSet<Exception>()).Add(exception);
            return exception;
        }

        public static void Report(Exception exception)
        {
            if (IsPropagating(exception)) ExceptionDispatchInfo.Capture(exception).Throw();
            try { ExceptionHandler.Report(exception); }
            catch (Exception failure)
            {
                (_propagating ??= new HashSet<Exception>()).Add(failure);
                throw;
            }
        }

        public static void Run(Action action, List<Exception> errors)
        {
            if (action == null) return;
            try { action(); }
            catch (Exception exception) { errors.Add(exception); }
        }

        public static void Invoke<T>(
            Action<T> handlers, T value, Func<bool> active, Action<Action<T>, Exception> fail)
        {
            if (handlers == null) return;

            foreach (Action<T> handler in handlers.GetInvocationList())
            {
                if (!active()) return;

                try { handler(value); }
                catch (SpatialEngineException) { throw; }
                catch (Exception exception) when (_handled?.Contains(exception) == true) { }
                catch (Exception exception) when (!IsPropagating(exception)) { fail(handler, exception); }
            }
        }

        public static void Invoke(Action handlers, Func<bool> active, Action<Action, Exception> fail)
        {
            if (handlers == null) return;

            foreach (Action handler in handlers.GetInvocationList())
            {
                if (!active()) return;

                try { handler(); }
                catch (SpatialEngineException) { throw; }
                catch (Exception exception) when (_handled?.Contains(exception) == true) { }
                catch (Exception exception) when (!IsPropagating(exception)) { fail(handler, exception); }
            }
        }

        public static void Complete(List<Exception> errors)
        {
            foreach (var error in errors)
            {
                if (error is SpatialEngineException) ExceptionDispatchInfo.Capture(error).Throw();
                Report(error);
            }
        }

        public static void Notify(List<Action> callbacks)
        {
            foreach (var callback in callbacks)
            {
                try { callback(); }
                catch (Exception exception) { Report(exception); }
            }
        }
    }
}
