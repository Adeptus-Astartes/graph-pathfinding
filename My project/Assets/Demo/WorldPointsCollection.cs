using System.Collections.Generic;
using UnityEngine;

namespace DefaultNamespace
{
    public class WorldPointsCollection : MonoBehaviour
    {
        [SerializeField] private List<WorldPoint> _points = new();

        public IReadOnlyList<WorldPoint> Points => _points;
    }
}