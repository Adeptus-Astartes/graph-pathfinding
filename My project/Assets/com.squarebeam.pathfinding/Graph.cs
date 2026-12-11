using System.Collections.Generic;
using System.Linq;

namespace SquareBeam.Pathfinding
{
    public class Graph<T>
    {
        private readonly Dictionary<T, Node<T>> _nodes = new();
    
    public void Connect(T a, T b)
    {
        var nodeA = FindNode(a);
        var nodeB = FindNode(b);
    
        if (!nodeA.Children.Contains(nodeB))
        {
            nodeA.Children.Add(nodeB);
        }
    }
    
    public List<Node<T>> FindPath(Node<T> root,  T value)
    {
        var parents = new Dictionary<Node<T>, Node<T>>();
        var queue = new Queue<Node<T>>();
        
        parents.Add(root, null);
        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            var currentNode = queue.Dequeue();
            
            // Reassemble Path
            if (currentNode.Value.Equals(value))
            {
                var stack = new Stack<Node<T>>();
                var node = currentNode;
                
                while (node != null)
                {
                    stack.Push(node);
                    node = parents[node];
                }
                return stack.ToList();;
            }
            
            foreach (var child in currentNode.Children)
            {
                if(parents.TryAdd(child, currentNode))
                    queue.Enqueue(child);
            }
        }

        return null;
    }

    public Node<T> AddNode(T value)
    {
        if (!_nodes.TryGetValue(value, out var node))
        {
            node = new Node<T>(value);
            _nodes.Add(value, node);
        }
        return node;
    }

    public Node<T> FindNode(T value)
    {
        return _nodes.GetValueOrDefault(value);
    }
    }
}
