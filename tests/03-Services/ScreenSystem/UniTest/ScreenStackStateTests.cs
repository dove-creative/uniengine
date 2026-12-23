using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BlackThunder.UniEngine.ScreenSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("ScreenSystem")]
    public class ScreenStackStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomScreens(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(_ => new[]
            {
                "OpenCover", "OpenCover", "OpenBeside", "OpenBeside", "Back", "CloseBottom", "CloseMiddle",
                "CloseClosed", "CloseAll", "Block", "Unblock",
            }, Verify), seed);

        // Compares the stack with a model that keeps the numbers of the open screens in a list.
        private static void Verify(string[] history)
        {
            var stack = new ScreenStack();
            var layers = new List<ScreenLayer>();
            var closed = new List<int>();
            var open = new List<int>();
            var expectedClosed = new List<int>();
            var blocks = new Stack<IDisposable>();
            foreach (var action in history)
            {
                switch (action)
                {
                    case "OpenCover":
                        Open(ScreenMode.Cover);
                        break;
                    case "OpenBeside":
                        Open(ScreenMode.Beside);
                        break;
                    case "Back":
                        var expected = blocks.Count == 0 && open.Count > 0;
                        Assert.That(stack.Back(), Is.EqualTo(expected), action);
                        if (expected) CloseFrom(open.Count - 1);
                        break;
                    case "CloseBottom":
                        if (open.Count > 0) Close(0);
                        break;
                    case "CloseMiddle":
                        if (open.Count > 0) Close(open.Count / 2);
                        break;
                    case "CloseClosed":
                        if (expectedClosed.Count > 0) layers[expectedClosed[0]].Close();
                        break;
                    case "CloseAll":
                        stack.CloseAll();
                        CloseFrom(0);
                        break;
                    case "Block":
                        blocks.Push(stack.Block());
                        break;
                    case "Unblock":
                        if (blocks.Count > 0) blocks.Pop().Dispose();
                        break;
                }

                Check(action);
            }

            void Open(ScreenMode mode)
            {
                var number = layers.Count;
                var layer = stack.Open(mode);
                layer.Closed += () => closed.Add(number);
                layers.Add(layer);
                open.Add(number);
            }

            void Close(int index)
            {
                layers[open[index]].Close();
                CloseFrom(index);
            }

            void CloseFrom(int index)
            {
                for (var i = open.Count - 1; i >= index; i--) expectedClosed.Add(open[i]);
                open.RemoveRange(index, open.Count - index);
            }

            void Check(string action)
            {
                var covers = open.Where(number => layers[number].Mode == ScreenMode.Cover).ToArray();
                var free = blocks.Count == 0;
                Assert.That(stack.Layers, Is.EqualTo(open.Select(number => layers[number])), action);
                Assert.That(stack.Top, Is.SameAs(open.Count > 0 ? layers[open.Last()] : null), action);
                Assert.That(stack.TopCover, Is.SameAs(covers.Length > 0 ? layers[covers.Last()] : null), action);
                Assert.That(stack.IsBlocked, Is.EqualTo(!free), action);
                Assert.That(stack.AcceptsInputBelow, Is.EqualTo(free && covers.Length == 0), action);
                Assert.That(closed, Is.EqualTo(expectedClosed), action);
                for (var number = 0; number < layers.Count; number++)
                {
                    var isOpen = open.Contains(number);
                    Assert.That(layers[number].IsOpen, Is.EqualTo(isOpen), action);

                    // Later screens have higher numbers, so a cover hides every lower number.
                    var isCovered = covers.Any(cover => cover > number);
                    Assert.That(layers[number].AcceptsInput, Is.EqualTo(isOpen && free && !isCovered), action);
                }
            }
        }
    }
}
