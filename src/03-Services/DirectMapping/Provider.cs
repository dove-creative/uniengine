using System;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// What all objects with a Stream of their own have in common.
    /// </summary>
    public abstract class Provider : IProvider
    {
        // Front
        public DirectMappingSpace Space { get; }
        public Guid Id { get; private set; }
        public string Name
        {
            get => _name;
            set => _name = value ?? "";
        }
        public string File
        {
            get => _file;
            set
            {
                Node.ThrowIfDisposed();
                _file = Space.AcceptFile(value);
            }
        }

        // Property
        public bool IsDisposed => Node.IsDisposed;

        // Internal
        private protected abstract StreamNode Node { get; }
        private string _name;
        private string _file;


        // Content
        // Only an object that was there before has an id already.
        private protected Provider(DirectMappingSpace space, Guid? id, string name, string file)
        {
            Space = space ?? throw new ArgumentNullException(nameof(space));
            (Id, Name) = (space.Accept(id), name);
            _file = space.AcceptFile(file ?? DirectMappingSpace.DefaultFile);
        }

        // Comes last in each constructor, so that the space never has an object that was not finished.
        private protected void Join() => Space.Add(this);

        public void RenewId()
        {
            Node.ThrowIfDisposed();
            Space.Remove(this);
            Id = Space.Accept(null);
            Space.Add(this);
        }

        public virtual void Dispose()
        {
            Space.Remove(this);
            Node.Dispose();
        }
    }
}
