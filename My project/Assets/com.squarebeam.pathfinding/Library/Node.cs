using System.Collections.Generic;

namespace SquareBeam.Pathfinding
{
    public class Node<T>
    {
        private T _value;
        private List<Node<T>> children;
    
        public T Value => _value;
        public List<Node<T>> Children => children;

        public Node(T value)
        {
            _value = value;
            children = new List<Node<T>>();
        }
    }
}