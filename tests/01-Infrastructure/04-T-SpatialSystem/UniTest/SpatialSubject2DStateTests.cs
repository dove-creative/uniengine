using System.Numerics;
using System;
using System.Linq;
using System.Threading.Tasks;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem")]
    public class SpatialSubject2DStateTests
    {
        private static readonly string[] Actions = { "a", "b", "c", "filter", "stay", "reenter" };

        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task GroupedContactPath(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(_ => Actions, Verify), seed);

        private static void Verify(string[] history)
        {
            using var fixture = new SpatialFixture2D();
            var enters = 0;
            var exits = 0;
            var stays = 0;
            var expectedEnter = 0;
            var expectedExit = 0;
            var expectedStay = 0;
            var self = SpatialSubject2DTests.Create(fixture, new object(), new ColliderCallbacks<Vector2>(
                collisionEnter: _ => enters++, collisionStay: _ => stays++, collisionExit: _ => exits++));
            var subject = new object();
            var others = Enumerable.Range(0, 3).Select(_ => SpatialSubject2DTests.Create(fixture, subject)).ToArray();
            var active = new bool[3];
            var ids = new long[3];
            var next = 0L;
            var allowed = true;
            foreach (var action in history)
            {
                var before = active.Count(value => value);
                var reentered = false;
                if (action == "filter")
                {
                    allowed = !allowed;
                    self.Masks = allowed ? uint.MaxValue : 0U;
                    if (!allowed) Array.Clear(active, 0, active.Length);
                }
                else if (action == "reenter" && before != 0)
                {
                    for (var i = 0; i < 3; i++)
                        if (active[i]) SpatialSubject2DTests.Send(fixture, self, others[i], CollisionPhase.Exit,
                            ids[i]);
                    Array.Clear(active, 0, 3);
                    active[0] = true;
                    ids[0] = ++next;
                    SpatialSubject2DTests.Send(fixture, self, others[0], CollisionPhase.Enter, ids[0]);
                    expectedExit++;
                    expectedEnter++;
                    reentered = true;
                }
                else if (action.Length == 1 && allowed)
                {
                    var i = action[0] - 'a';
                    active[i] = !active[i];
                    if (active[i]) ids[i] = ++next;
                    SpatialSubject2DTests.Send(fixture, self, others[i],
                        active[i] ? CollisionPhase.Enter : CollisionPhase.Exit, ids[i]);
                }
                var after = active.Count(value => value);
                if (!reentered)
                {
                    if (before == 0 && after != 0) expectedEnter++;
                    else if (before != 0 && after == 0) expectedExit++;
                    else if (after != 0) expectedStay++;
                }
                fixture.Space.Update(0.02f);
                Assert.That((enters, exits, stays), Is.EqualTo((expectedEnter, expectedExit, expectedStay)));
                Assert.That(self.Collisions.Count, Is.EqualTo(after == 0 ? 0 : 1));
                if (after != 0) Assert.That(self.Collisions[0].Contacts.Count, Is.EqualTo(after));
            }
        }
    }
}
