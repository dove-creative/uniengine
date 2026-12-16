using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.Simplex
{
    // Finds shapes by the boxes around them. Every branch holds two nodes in one box, and whatever is not in a box is
    // skipped together. The tree is kept about equally deep everywhere, whatever order the shapes come in.
    internal class SimplexTree3D<T>
    {
        public class Node
        {
            public T Item { get; set; }
            public Simplex3D Shape { get; set; }
            public long Order { get; set; }
            public SimplexBounds3D Bounds { get; set; }
            public Node Parent { get; set; }
            public Node Left { get; set; }
            public Node Right { get; set; }
            public int Height { get; set; }
            public bool IsLeaf => Left == null;
        }

        // Internal
        private Node _root;


        // Content
        public void Add(Node leaf)
        {
            if (_root == null)
            {
                _root = leaf;
                return;
            }

            var sibling = FindSibling(leaf.Bounds);
            var branch = new Node { Left = sibling, Right = leaf };
            Replace(sibling, branch);
            (sibling.Parent, leaf.Parent) = (branch, branch);
            Refit(branch);
        }

        // Goes down as long as that enlarges the boxes by less than staying.
        private Node FindSibling(SimplexBounds3D bounds)
        {
            var node = _root;

            while (!node.IsLeaf)
            {
                var joined = node.Bounds.Union(bounds).Extent;
                var growth = joined - node.Bounds.Extent;
                var (left, right) = (GetCost(node.Left) + growth, GetCost(node.Right) + growth);
                if (joined < left && joined < right) break;

                node = left < right ? node.Left : node.Right;
            }

            return node;

            double GetCost(Node each)
            {
                var joined = each.Bounds.Union(bounds).Extent;
                return each.IsLeaf ? joined : joined - each.Bounds.Extent;
            }
        }

        public void Remove(Node leaf)
        {
            if (leaf == _root)
            {
                _root = null;
                return;
            }

            var branch = leaf.Parent;
            var sibling = branch.Left == leaf ? branch.Right : branch.Left;
            Replace(branch, sibling);
            leaf.Parent = null;
            Refit(sibling.Parent);
        }

        public IEnumerable<Node> Find(Func<SimplexBounds3D, bool> isNear)
        {
            if (_root == null) yield break;
            var next = new Stack<Node>();
            next.Push(_root);

            while (next.Count > 0)
            {
                var node = next.Pop();
                if (!isNear(node.Bounds)) continue;

                if (node.IsLeaf)
                {
                    yield return node;
                    continue;
                }

                next.Push(node.Left);
                next.Push(node.Right);
            }
        }

        // Puts a node where another one was. The other one keeps what is below it.
        private void Replace(Node node, Node other)
        {
            var parent = node.Parent;
            other.Parent = parent;

            if (parent == null) _root = other;
            else if (parent.Left == node) parent.Left = other;
            else parent.Right = other;
        }

        // Corrects a branch and everything above it.
        private void Refit(Node branch)
        {
            for (var node = branch; node != null; node = node.Parent)
            {
                node = Balance(node);
                Measure(node);
            }
        }

        // When one side is deeper by two, its top takes the place of the branch, and the branch takes the less deep
        // node below it in exchange.
        private Node Balance(Node branch)
        {
            var difference = branch.Right.Height - branch.Left.Height;
            if (Math.Abs(difference) < 2) return branch;

            var top = difference > 0 ? branch.Right : branch.Left;
            var isLeftLess = top.Left.Height < top.Right.Height;
            var given = isLeftLess ? top.Left : top.Right;

            Replace(branch, top);
            if (isLeftLess) top.Left = branch;
            else top.Right = branch;
            branch.Parent = top;
            if (difference > 0) branch.Right = given;
            else branch.Left = given;
            given.Parent = branch;

            Measure(branch);
            return top;
        }

        private static void Measure(Node branch)
        {
            branch.Height = 1 + Math.Max(branch.Left.Height, branch.Right.Height);
            branch.Bounds = branch.Left.Bounds.Union(branch.Right.Bounds);
        }
    }
}
