using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BlackThunder.UniTest;
using BlackThunder.UniEngine.Core;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    public class ObjectPoolStateProjectTests
    {
        // Internal
        private const int Capacity = 3;

        private static readonly string[] _fixedPath =
        {
            "Observe", "Rent", "Rent", "Return", "ReturnTwice", "Rent", "Rent", "Rent", "FailReset", "Observe",
            "Return", "Return", "Return", "Rent", "Rent", "Rent", "Rent", "Return", "Return", "Return", "Return",
            "Dispose", "RentDisposed", "Dispose", "Replace", "Rent", "Rent", "Return", "Dispose", "Return", "Replace"
        };

        private class Item : IReusable, IDisposable
        {
            public int Number { get; }
            public string Value { get; set; }
            public int Resets { get; private set; }
            public int Disposals { get; private set; }
            public bool Fail { get; set; }

            public Item(int number) => Number = number;

            public void Reset()
            {
                Resets++;
                if (Fail) throw new ApplicationException("reset");

                Value = null;
            }

            public void Dispose() => Disposals++;
        }

        // The numbers are counted apart from the pool: which objects are lent, how many are kept,
        // and how often each one had to be cleared and discarded.
        private class PoolModel : Model
        {
            public ObjectPool<Item> Pool => (ObjectPool<Item>)Subject;
            public List<Item> Created { get; } = new();
            public List<Item> Lent { get; } = new();
            public List<Item> Kept { get; } = new();
            public Dictionary<int, int> Resets { get; } = new();
            public HashSet<int> Discarded { get; } = new();
            public bool Disposed { get; set; }
        }

        private class PoolProject : CompactProject<PoolModel>
        {
            private readonly bool _continuous;

            public PoolProject(bool continuous = false) : base(ExecutionMode.Inline) => _continuous = continuous;

            public override IEnumerable<CompactLab<PoolModel>> CreateCompactLabs(PoolModel model)
            {
                if (model.ExecutionCount == 0)
                {
                    yield return Checked("Create", Create);
                    yield break;
                }

                if (!_continuous && model.ExecutionCount > _fixedPath.Length) yield break;

                foreach (var lab in Operations(model))
                {
                    if (_continuous || lab.Id == _fixedPath[model.ExecutionCount - 1]) yield return lab;
                }
            }

            private IEnumerable<CompactLab<PoolModel>> Operations(PoolModel model)
            {
                yield return Checked("Observe", state =>
                    Assert.Throws<ArgumentNullException>(() => state.Pool.Return(null)));
                yield return Checked("Dispose", state =>
                {
                    state.Pool.Dispose();
                    state.Disposed = true;
                    foreach (var item in state.Kept) state.Discarded.Add(item.Number);
                    state.Kept.Clear();
                });

                if (model.Disposed)
                {
                    yield return Checked("RentDisposed", state =>
                        Assert.Throws<ObjectDisposedException>(() => state.Pool.Rent()));
                    yield return Checked("Replace", Create);
                }
                else yield return Checked("Rent", Rent);

                if (model.Kept.Count > 0)
                {
                    yield return Checked("ReturnTwice", state =>
                        Assert.Throws<InvalidOperationException>(() => state.Pool.Return(state.Kept[0])));
                }

                if (model.Lent.Count == 0) yield break;

                yield return Checked("Return", state => Return(state, false));
                yield return Checked("FailReset", state => Return(state, true));
            }

            private static CompactLab<PoolModel> Checked(string id, Action<PoolModel> actor) =>
                new(id, actor: actor, asserter: AssertState);

            // A new pool starts empty. The objects lent by the former one stay with their renters.
            private static void Create(PoolModel model)
            {
                model.Subject = new ObjectPool<Item>(() =>
                {
                    model.Created.Add(new Item(model.Created.Count));
                    return model.Created.Last();
                }, Capacity);

                model.Disposed = false;
            }

            private static void Rent(PoolModel model)
            {
                var created = model.Created.Count;
                var item = model.Pool.Rent();

                if (model.Kept.Count > 0)
                {
                    Assert.That(model.Created.Count, Is.EqualTo(created));
                    Assert.That(model.Kept.Remove(item), Is.True);
                }
                else Assert.That(item, Is.SameAs(model.Created[created]));

                Assert.That(item.Value, Is.Null);
                item.Value = $"rental {model.ExecutionCount}";
                model.Lent.Add(item);
            }

            private static void Return(PoolModel model, bool fail)
            {
                var item = model.Lent[model.ExecutionCount % model.Lent.Count];
                item.Fail = fail;
                model.Lent.Remove(item);
                model.Resets[item.Number] = model.Resets.GetValueOrDefault(item.Number) + 1;

                if (fail) Assert.Throws<ApplicationException>(() => model.Pool.Return(item));
                else model.Pool.Return(item);

                if (fail || model.Disposed || model.Kept.Count == Capacity) model.Discarded.Add(item.Number);
                else model.Kept.Add(item);
            }

            private static void AssertState(PoolModel model)
            {
                Assert.That(model.Pool.IsDisposed, Is.EqualTo(model.Disposed));
                Assert.That(model.Pool.Count, Is.EqualTo(model.Kept.Count));
                Assert.That(model.Pool.Capacity, Is.EqualTo(Capacity));
                Assert.That(model.Kept.Select(item => item.Value), Is.All.Null);
                Assert.That(model.Lent.Select(item => item.Value), Is.All.Not.Null);

                foreach (var item in model.Created)
                {
                    var resets = model.Resets.GetValueOrDefault(item.Number);
                    var disposals = model.Discarded.Contains(item.Number) ? 1 : 0;
                    Assert.That(item.Resets, Is.EqualTo(resets), $"resets {item.Number}");
                    Assert.That(item.Disposals, Is.EqualTo(disposals), $"disposals {item.Number}");
                }
            }
        }


        // Content
        [Test]
        public async Task FixedPathRentsReturnsAndReplacesPools()
        {
            var result = await new PoolProject().Execute(_fixedPath.Length + 1);
            Assert.That(result.AllSucceed(out var cancelled), Is.True, result.GetReport().ToJson());
            Assert.That(cancelled, Is.False);
            Assert.That(result.GetLastNode().Model.ExecutionCount, Is.EqualTo(_fixedPath.Length + 1));
        }

        [Category("RandomContinuous")]
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public Task RandomContinuousRentals(int seed) =>
            RandomContinuousTest.RunAsync(new PoolProject(continuous: true), seed);
    }
}
