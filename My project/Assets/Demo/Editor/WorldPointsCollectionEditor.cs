using System.Linq;
using UnityEditor;
using UnityEditor.Actions;
using UnityEditor.EditorTools;
using UnityEngine.UIElements;
using UnityEngine;

namespace DefaultNamespace
{
    [EditorToolContext("World Points", typeof(WorldPointsCollection))]
    public class WorldPointsCollectionEditor : EditorToolContext
    {
        private const float PickRadius = 10f;
        private SceneView _pointerView;
        private Ray _pointerRay;
        private WorldPoint _hoveredPoint;
        private WorldPoint _selectedPoint;
        private WorldPoint _connectionSource;
        private bool _oneWay;

        public override void OnWillBeDeactivated()
        {
            _connectionSource = null;
            _selectedPoint = null;
        }

        private void OnEnable()
        {
            // Unity assigns the component target after creating the context instance.
            EditorApplication.delayCall += ActivateForSelection;
        }

        private void OnDisable()
        {
            EditorApplication.delayCall -= ActivateForSelection;
        }

        private void ActivateForSelection()
        {
            if (target is WorldPointsCollection collection &&
                Selection.activeGameObject == collection.gameObject &&
                ToolManager.activeContextType == typeof(GameObjectToolContext))
                ToolManager.SetActiveContext<WorldPointsCollectionEditor>();
        }

        public override void OnToolGUI(EditorWindow window)
        {
            if (window is not SceneView view || target is not WorldPointsCollection collection)
                return;

            var input = Event.current;
            if (input.type == EventType.Repaint || input.isMouse)
            {
                _pointerView = view;
                _pointerRay = HandleUtility.GUIPointToWorldRay(input.mousePosition);
                var point = PickPoint(collection, input.mousePosition, view.camera);
                if (point != _hoveredPoint)
                {
                    _hoveredPoint = point;
                    view.Repaint();
                }
            }

            if (input.type == EventType.Repaint)
                DrawPointFeedback(view, collection);

            var source = _connectionSource;
            if (source == null)
            {
                if (_selectedPoint != null)
                    DrawPositionHandle(_selectedPoint);

                if (IsPointClick(input))
                {
                    _selectedPoint = _hoveredPoint;
                    input.Use();
                    SceneView.RepaintAll();
                }
                return;
            }

            if (input.type == EventType.KeyDown && input.keyCode == KeyCode.Escape)
            {
                EndConnecting();
                input.Use();
            }
            else if (IsPointClick(input) && _hoveredPoint != source)
            {
                ChangeConnection(source, _hoveredPoint, _oneWay, disconnect: false);
                input.Use();
            }
        }

        private bool IsPointClick(Event input)
        {
            return input.type == EventType.MouseDown && input.button == 0 && !input.alt &&
                   !Tools.viewToolActive && _hoveredPoint != null && GUIUtility.hotControl == 0;
        }

        private static void DrawPositionHandle(WorldPoint point)
        {
            var pointTransform = point.transform;
            var rotation = Tools.pivotRotation == PivotRotation.Local ? pointTransform.rotation : Quaternion.identity;
            EditorGUI.BeginChangeCheck();
            var position = Handles.PositionHandle(pointTransform.position, rotation);
            if (!EditorGUI.EndChangeCheck())
                return;

            Undo.RecordObject(pointTransform, "Move World Point");
            pointTransform.position = position;
            PrefabUtility.RecordPrefabInstancePropertyModifications(pointTransform);
            SceneView.RepaintAll();
        }

        public override void PopulateMenu(DropdownMenu menu)
        {
            ContextMenuUtility.AddGameObjectEntriesTo(menu);
            if (target is not WorldPointsCollection collection || _pointerView == null ||
                _pointerView != EditorWindow.mouseOverWindow)
                return;

            menu.AppendSeparator();
            var point = _hoveredPoint;
            var source = _connectionSource;
            if (source != null)
            {
                var oneWay = _oneWay;
                if (point != null && point != source &&
                    (HasNeighbor(source, point) || (!oneWay && HasNeighbor(point, source))))
                {
                    menu.AppendAction("Disconnect from Source",
                        _ => ChangeConnection(source, point, oneWay, disconnect: true));
                }
                menu.AppendAction("Finish Connecting", _ => EndConnecting());
                return;
            }

            if (point != null)
            {
                menu.AppendAction("Connect Neighbors", _ => BeginConnecting(point, oneWay: false));
                menu.AppendAction("Connect One Way", _ => BeginConnecting(point, oneWay: true));
                menu.AppendAction($"Delete World Point ({point.name.Replace('/', '∕')})",
                    _ => DeletePoint(point));
                return;
            }

            var plane = new Plane(collection.transform.up, collection.transform.position);
            const string addLabel = "Add World Point Here";
            if (plane.Raycast(_pointerRay, out var distance))
            {
                var position = _pointerRay.GetPoint(distance);
                menu.AppendAction(addLabel, _ => AddPoint(collection, position));
            }
            else
            {
                menu.AppendAction(addLabel, null, DropdownMenuAction.Status.Disabled);
            }
        }

        private static WorldPoint PickPoint(WorldPointsCollection collection, Vector2 mouse, Camera camera)
        {
            WorldPoint closest = null;
            var bestDistance = PickRadius * PickRadius;
            var bestDepth = float.PositiveInfinity;
            foreach (var point in collection.Points)
            {
                if (point == null)
                    continue;

                var screen = HandleUtility.WorldToGUIPointWithDepth(point.transform.position);
                if (screen.z < camera.nearClipPlane || screen.z > camera.farClipPlane)
                    continue;

                var distance = ((Vector2)screen - mouse).sqrMagnitude;
                if (distance > bestDistance || (distance == bestDistance && screen.z >= bestDepth))
                    continue;

                closest = point;
                bestDistance = distance;
                bestDepth = screen.z;
            }

            return closest;
        }

        private void BeginConnecting(WorldPoint point, bool oneWay)
        {
            _connectionSource = point;
            _oneWay = oneWay;
            _selectedPoint = null;
            SceneView.lastActiveSceneView?.ShowNotification(new GUIContent(
                oneWay ? "Click targets to connect one way. Esc to finish." :
                         "Click targets to connect both ways. Esc to finish."));
            SceneView.RepaintAll();
        }

        private void EndConnecting()
        {
            _connectionSource = null;
            SceneView.RepaintAll();
        }

        private void DrawPointFeedback(SceneView view, WorldPointsCollection collection)
        {
            var hovered = view == _pointerView ? _hoveredPoint : null;
            var source = _connectionSource;
            var highlighted = source != null ? source : _selectedPoint;
            using (new Handles.DrawingScope(Color.yellow))
            {
                if (highlighted != null)
                    DrawPointRing(view.camera, highlighted);
                if (hovered != null && hovered != highlighted)
                    DrawPointRing(view.camera, hovered);
            }

            using (new Handles.DrawingScope(Color.cyan))
            {
                foreach (var point in collection.Points)
                {
                    if (point == null)
                        continue;

                    foreach (var neighbor in point.Neighbors)
                    {
                        if (neighbor != null && !HasNeighbor(neighbor, point))
                            DrawArrow(point.transform.position, neighbor.transform.position);
                    }
                }
            }

            if (source == null)
                return;

            using (new Handles.DrawingScope(Color.green))
            {
                foreach (var neighbor in source.Neighbors)
                {
                    if (neighbor != null)
                        Handles.DrawLine(source.transform.position, neighbor.transform.position, 2f);
                }
            }

            if (hovered == null || hovered == source)
                return;

            using (new Handles.DrawingScope(Color.yellow))
            {
                var from = source.transform.position;
                var to = hovered.transform.position;
                Handles.DrawDottedLine(from, to, 4f);
                if (_oneWay)
                    DrawArrow(from, to);
            }
        }

        private static void DrawPointRing(Camera camera, WorldPoint point)
        {
            var position = point.transform.position;
            Handles.DrawWireDisc(position, camera.transform.forward,
                Mathf.Max(0.18f, HandleUtility.GetHandleSize(position) * 0.13f), 2f);
        }

        private static void DrawArrow(Vector3 from, Vector3 to)
        {
            var direction = to - from;
            if (direction.sqrMagnitude < 0.000001f)
                return;

            var position = Vector3.Lerp(from, to, 0.65f);
            var size = Mathf.Min(HandleUtility.GetHandleSize(position) * 0.16f, direction.magnitude * 0.25f);
            Handles.ArrowHandleCap(0, position, Quaternion.LookRotation(direction), size, EventType.Repaint);
        }

        private static bool HasNeighbor(WorldPoint from, WorldPoint to)
        {
            return from.Neighbors.Contains(to);
        }

        private static void ChangeConnection(WorldPoint from, WorldPoint to, bool oneWay, bool disconnect)
        {
            if (from == null || to == null || from == to)
                return;

            var changeForward = HasNeighbor(from, to) == disconnect;
            var changeBack = !oneWay && HasNeighbor(to, from) == disconnect;
            if (!changeForward && !changeBack)
                return;

            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(disconnect ? "Disconnect World Points" : "Connect World Points");

            if (changeForward)
                UpdateNeighbor(from, to, disconnect);
            if (changeBack)
                UpdateNeighbor(to, from, disconnect);

            Undo.CollapseUndoOperations(group);
            SceneView.RepaintAll();
        }

        private static void UpdateNeighbor(WorldPoint from, WorldPoint to, bool disconnect)
        {
            if (disconnect)
            {
                RemoveReferences(from, "_neighbors", to);
                return;
            }

            var serialized = new SerializedObject(from);
            var neighbors = serialized.FindProperty("_neighbors");
            neighbors.arraySize++;
            neighbors.GetArrayElementAtIndex(neighbors.arraySize - 1).objectReferenceValue = to;
            serialized.ApplyModifiedProperties();
        }

        private void AddPoint(WorldPointsCollection collection, Vector3 position)
        {
            if (collection == null)
                return;

            const string action = "Add World Point";
            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(action);

            var parent = collection.transform;
            var pointObject = new GameObject(GameObjectUtility.GetUniqueNameForSibling(parent, "Point"));
            Undo.RegisterCreatedObjectUndo(pointObject, action);
            Undo.SetTransformParent(pointObject.transform, parent, action);
            Undo.RecordObject(pointObject.transform, action);
            pointObject.transform.position = position;
            var point = Undo.AddComponent<WorldPoint>(pointObject);

            var owner = new SerializedObject(collection);
            var points = owner.FindProperty("_points");
            points.arraySize++;
            points.GetArrayElementAtIndex(points.arraySize - 1).objectReferenceValue = point;
            owner.ApplyModifiedProperties();
            _selectedPoint = point;
            Undo.CollapseUndoOperations(group);
            SceneView.RepaintAll();
        }

        private static void DeletePoint(WorldPoint point)
        {
            if (point == null)
                return;

            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Delete World Point");
            foreach (var root in point.gameObject.scene.GetRootGameObjects())
            {
                foreach (var collection in root.GetComponentsInChildren<WorldPointsCollection>(true))
                    RemoveReferences(collection, "_points", point);
                foreach (var neighbor in root.GetComponentsInChildren<WorldPoint>(true))
                    RemoveReferences(neighbor, "_neighbors", point);
            }

            Undo.DestroyObjectImmediate(point.gameObject);
            Undo.CollapseUndoOperations(group);
            SceneView.RepaintAll();
        }

        private static void RemoveReferences(Object owner, string propertyName, WorldPoint point)
        {
            var serialized = new SerializedObject(owner);
            var list = serialized.FindProperty(propertyName);
            for (var i = list.arraySize - 1; i >= 0; i--)
            {
                var entry = list.GetArrayElementAtIndex(i);
                if (entry.objectReferenceValue == point)
                {
                    entry.objectReferenceValue = null;
                    list.DeleteArrayElementAtIndex(i);
                }
            }
            serialized.ApplyModifiedProperties();
        }
    }
}
