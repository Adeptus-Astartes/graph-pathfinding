using System.Collections.Generic;
using UnityEngine;

namespace DefaultNamespace
{
    public class WorldPoint : MonoBehaviour
    {
        [SerializeField] private List<WorldPoint> _neighbors = new();

        public IReadOnlyList<WorldPoint> Neighbors => _neighbors;
    }
}