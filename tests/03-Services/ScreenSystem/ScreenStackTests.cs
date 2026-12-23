using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Infrastructure;
using BlackThunder.UniEngine.ScreenSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("ScreenSystem")]
    public class ScreenStackTests
    {
        private ScreenStack _stack;
        private List<string> _closed;


        [SetUp]
        public void SetUp() => (_stack, _closed) = (new ScreenStack(), new List<string>());

        [TearDown]
        public void TearDown() => ExceptionHandler.SetHandler(null);

        private ScreenLayer Open(string name, ScreenMode mode = ScreenMode.Cover)
        {
            var layer = _stack.Open(mode);
            layer.Closed += () => _closed.Add(name);
            return layer;
        }

        // Order --------------------
        [Test]
        public void AnEmptyStackLeavesTheInputToWhatLiesBelow()
        {
            Assert.That(_stack.Layers, Is.Empty);
            Assert.That(_stack.Top, Is.Null);
            Assert.That(_stack.TopCover, Is.Null);
            Assert.That(_stack.IsBlocked, Is.False);
            Assert.That(_stack.AcceptsInputBelow, Is.True);
        }

        [Test]
        public void ScreensAreKeptInTheOrderTheyWereOpened()
        {
            var menu = Open("Menu");
            var page = Open("Page");
            var panel = Open("Panel", ScreenMode.Beside);

            Assert.That(_stack.Layers, Is.EqualTo(new[] { menu, page, panel }));
            Assert.That(_stack.Top, Is.SameAs(panel));
            Assert.That(_stack.TopCover, Is.SameAs(page));
            Assert.That(panel.Mode, Is.EqualTo(ScreenMode.Beside));
        }

        [Test]
        public void AListThatWasReadBeforeDoesNotChange()
        {
            var menu = Open("Menu");
            var before = _stack.Layers;
            Open("Page");
            _stack.CloseAll();

            Assert.That(before, Is.EqualTo(new[] { menu }));
        }

        [Test]
        public void OpeningNeedsADefinedMode()
        {
            Assert.That(() => _stack.Open((ScreenMode)2), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(_stack.Layers, Is.Empty);
        }

        // Closing --------------------
        [Test]
        public void BackClosesOneScreenFromTheTop()
        {
            var menu = Open("Menu");
            var page = Open("Page");

            Assert.That(_stack.Back(), Is.True);
            Assert.That(page.IsOpen, Is.False);
            Assert.That(menu.IsOpen, Is.True);
            Assert.That(_stack.Top, Is.SameAs(menu));

            Assert.That(_stack.Back(), Is.True);
            Assert.That(_stack.Back(), Is.False);
            Assert.That(_closed, Is.EqualTo(new[] { "Page", "Menu" }));
        }

        [Test]
        public void ClosingAScreenClosesTheOnesAboveFirst()
        {
            var panel = Open("Panel", ScreenMode.Beside);
            var menu = Open("Menu");
            Open("Page");
            Open("List");
            menu.Close();

            Assert.That(_closed, Is.EqualTo(new[] { "List", "Page", "Menu" }));
            Assert.That(_stack.Layers, Is.EqualTo(new[] { panel }));
        }

        [Test]
        public void CloseAllClosesFromTheTop()
        {
            _stack.CloseAll();
            Open("Panel", ScreenMode.Beside);
            Open("Menu");
            _stack.CloseAll();

            Assert.That(_closed, Is.EqualTo(new[] { "Menu", "Panel" }));
            Assert.That(_stack.Layers, Is.Empty);
        }

        [Test]
        public void ClosingAgainDoesNothing()
        {
            var menu = Open("Menu");
            menu.Close();
            var other = Open("Other");
            menu.Close();

            Assert.That(_closed, Is.EqualTo(new[] { "Menu" }));
            Assert.That(other.IsOpen, Is.True);
        }

        // Input --------------------
        [Test]
        public void ACoverTakesTheInputFromEverythingBehind()
        {
            var panel = Open("Panel", ScreenMode.Beside);
            Assert.That(panel.AcceptsInput, Is.True);
            Assert.That(_stack.AcceptsInputBelow, Is.True);

            var menu = Open("Menu");
            var list = Open("List", ScreenMode.Beside);
            Assert.That(panel.AcceptsInput, Is.False);
            Assert.That(menu.AcceptsInput, Is.True);
            Assert.That(list.AcceptsInput, Is.True);
            Assert.That(_stack.AcceptsInputBelow, Is.False);

            menu.Close();
            Assert.That(panel.AcceptsInput, Is.True);
            Assert.That(menu.AcceptsInput, Is.False);
            Assert.That(_stack.AcceptsInputBelow, Is.True);
        }

        [Test]
        public void BlockingKeepsEverybodyFromTheInputUntilTheLastBlockEnds()
        {
            var menu = Open("Menu");
            var first = _stack.Block();
            var second = _stack.Block();
            first.Dispose();
            first.Dispose();

            Assert.That(_stack.IsBlocked, Is.True);
            Assert.That(menu.AcceptsInput, Is.False);
            Assert.That(_stack.Back(), Is.False);

            second.Dispose();
            Assert.That(_stack.IsBlocked, Is.False);
            Assert.That(menu.AcceptsInput, Is.True);
            Assert.That(_stack.Back(), Is.True);
        }

        [Test]
        public void TheApplicationCanOpenAndCloseWhileTheInputIsBlocked()
        {
            using var block = _stack.Block();
            Assert.That(_stack.AcceptsInputBelow, Is.False);

            var menu = Open("Menu");
            menu.Close();
            Open("Page");
            _stack.CloseAll();

            Assert.That(_closed, Is.EqualTo(new[] { "Menu", "Page" }));
            Assert.That(_stack.AcceptsInputBelow, Is.False);
        }

        // Listeners --------------------
        [Test]
        public void ListenersSeeTheFinalOrder()
        {
            var panel = Open("Panel", ScreenMode.Beside);
            var menu = Open("Menu");
            var page = Open("Page");
            var seen = new List<bool>();
            page.Closed += () =>
                seen.AddRange(new[] { menu.IsOpen, _stack.Top == panel, panel.AcceptsInput, _stack.AcceptsInputBelow });
            menu.Close();

            Assert.That(seen, Is.EqualTo(new[] { false, true, true, true }));
        }

        [Test]
        public void AScreenOpenedByAListenerStaysOpen()
        {
            var settings = Open("Settings");
            var page = Open("Page");
            ScreenLayer guide = null;
            page.Closed += () => guide = Open("Guide");
            _stack.CloseAll();

            Assert.That(_closed, Is.EqualTo(new[] { "Page", "Settings" }));
            Assert.That(settings.IsOpen, Is.False);
            Assert.That(_stack.Layers, Is.EqualTo(new[] { guide }));
        }

        [Test]
        public void ClosingAnotherScreenFromAListenerTellsEachOnce()
        {
            var panel = Open("Panel", ScreenMode.Beside);
            var menu = Open("Menu");
            var page = Open("Page");
            page.Closed += () =>
            {
                menu.Close();
                panel.Close();
            };

            menu.Close();
            Assert.That(_closed, Is.EqualTo(new[] { "Page", "Panel", "Menu" }));
            Assert.That(_stack.Layers, Is.Empty);
        }

        [Test]
        public void AFailingListenerIsReportedAndTheOthersAreTold()
        {
            var reported = new List<string>();
            ExceptionHandler.SetHandler(exception => reported.Add(exception.Message));
            var menu = Open("Menu");
            var page = _stack.Open(ScreenMode.Cover);
            page.Closed += () => throw new InvalidOperationException("Broken");
            page.Closed += () => _closed.Add("Page");
            menu.Close();

            Assert.That(reported, Is.EqualTo(new[] { "Broken" }));
            Assert.That(_closed, Is.EqualTo(new[] { "Page", "Menu" }));
        }

        [Test]
        public void WithoutAHandlerTheFailureReachesTheCallerAndTheScreensAreClosed()
        {
            var menu = Open("Menu");
            _stack.Open(ScreenMode.Cover).Closed += () => throw new InvalidOperationException("Broken");

            Assert.That(() => menu.Close(), Throws.InvalidOperationException.With.Message.EqualTo("Broken"));
            Assert.That(menu.IsOpen, Is.False);
            Assert.That(_stack.Layers.Any(), Is.False);
            Assert.That(_stack.AcceptsInputBelow, Is.True);
        }

        // The application reads these every frame.
        [Test]
        public void ReadingWhoTakesInputAllocatesNothing()
        {
            var panel = Open("Panel", ScreenMode.Beside);
            Open("Menu");
            Read();

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) Read();
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);

            void Read() => _ = panel.AcceptsInput | _stack.AcceptsInputBelow | _stack.TopCover == _stack.Top;
        }
    }
}
