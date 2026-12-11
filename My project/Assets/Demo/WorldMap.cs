using System;
using SquareBeam.Pathfinding;
using UnityEngine;

namespace DefaultNamespace
{
    public class WorldMap : MonoBehaviour
    {
        [SerializeField] private WorldPointsCollection _pointsCollection;

        private void OnDrawGizmos()
        {
            
        }

        private void Start()
        {
            var graph = new Graph<string>();

            graph.AddNode("A");
            graph.AddNode("B");
            graph.AddNode("C");
            graph.AddNode("D");
            graph.AddNode("E");
            graph.AddNode("F");
            graph.AddNode("G");
            graph.AddNode("H");
            graph.AddNode("I");
            graph.AddNode("J");
            graph.AddNode("K");
        
            graph.Connect("A", "B");
            graph.Connect("A", "C");

            graph.Connect("B", "D");
            graph.Connect("B", "E");

            graph.Connect("C", "E");
            graph.Connect("C", "F");

            graph.Connect("D", "G");

            graph.Connect("E", "G");
            graph.Connect("E", "H");

            graph.Connect("F", "I");

            graph.Connect("G", "J");
            graph.Connect("H", "J");
        
            graph.AddNode("K");


            var startNode = graph.FindNode("A");
            var path = graph.FindPath(startNode, "J");
        }
    }
}