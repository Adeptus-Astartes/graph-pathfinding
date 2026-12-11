using UnityEngine;

namespace SquareBeam.Pathfinding
{
    public class NodeTransform : Node<Transform>
    {
        private Transform _value;
        
        public NodeTransform(Transform value) : base(value)
        {
            _value = value;
        }
    }
}