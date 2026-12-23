using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniTraffic
{
    // Designs one Avenue. The joints with others are found between both of its steps.
    internal class AvenueDesigner
    {
        // Front
        public Avenue Avenue { get; }
        // Null as long as the Avenue has no lanes or does not fit on its line.
        public AvenueShape Shape { get; private set; }
        public Design Design { get; private set; }

        // Internal
        private int? _version;
        private AvenueShape _drawn;
        private IReadOnlyList<Contact> _contacts = Array.Empty<Contact>();


        // Content
        public AvenueDesigner(Avenue avenue) => Avenue = avenue;

        // First the area. Returns whether there is another one.
        public bool Measure()
        {
            if (_version == Avenue.Spine.Version) return false;
            _version = Avenue.Spine.Version;
            Shape = Avenue.Spine.IsFit && Avenue.Lanes.Count > 0 ? new AvenueShape(Avenue) : null;
            return true;
        }

        // Then what lies along its outlines, which depends on the Avenues beside them.
        public void Draw(IReadOnlyList<Contact> contacts)
        {
            if (Shape == _drawn && contacts.SequenceEqual(_contacts)) return;
            (_drawn, _contacts, Design) = (Shape, contacts, null);
            if (Shape == null) return;

            foreach (var outline in Shape.Outlines) outline.SetContacts(contacts);
            Design = new Design(
                Shape.Faces.Concat(Shape.Outlines.SelectMany(outline => outline.CreateShoulders())),
                Shape.Lines.Concat(Shape.Outlines.SelectMany(outline => outline.CreateLines())));
        }
    }
}
