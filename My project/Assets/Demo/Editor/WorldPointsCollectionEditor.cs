using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.SceneManagement;
using UnityEngine.UIElements;
using UnityEngine;

namespace DefaultNamespace
{
    [EditorToolContext("World Points", typeof(WorldPointsCollection))]
    public class WorldPointsCollectionEditor : EditorToolContext
    {
        private const float PickRadius = 10f;
        private static WorldPointsCollection _pendingCollection;
        private static WorldPoint _pendingPoint;
        private SceneView _pointerView;
        private Ray _pointerRay;
        private WorldPoint _hoveredPoint;
        private WorldPoint _selectedPoint;
        private WorldPoint _connectionSource;
        private bool _oneWay;

        [InitializeOnLoadMethod]
        private static void RegisterScenePicking()
        {
            SceneView.duringSceneGui += PickWithoutCollectionSelection;
            EditorApplication.modifierKeysChanged += SceneView.RepaintAll;
        }

        private static void PickWithoutCollectionSelection(SceneView view)
        {
            var input = Event.current;
            if (!view.drawGizmos || !IsPlainLeftClick(input) ||
                ToolManager.activeContextType != typeof(GameObjectToolContext))
                return;

            var stage = StageUtility.GetCurrentStageHandle();
            var collections = Object.FindObjectsByType<WorldPointsCollection>()
                .Where(collection => StageUtility.GetStageHandle(collection.gameObject) == stage)
                .ToArray();
            var points = collections.SelectMany(collection => collection.Points).Distinct()
                .Where(point => point != null && StageUtility.GetStageHandle(point.gameObject) == stage);
            var point = PickPoint(points, input.mousePosition, view.camera);
            if (point == null)
                return;

            var owners = collections.Where(collection => collection.Points.Contains(point)).ToArray();
            var parent = point.GetComponentInParent<WorldPointsCollection>();
            if (owners.Contains(parent))
                SelectPoint(parent, point);
            else if (owners.Length == 1)
                SelectPoint(owners[0], point);
            else
                ShowCollectionMenu(owners, point);

            input.Use();
        }

        private static void ShowCollectionMenu(WorldPointsCollection[] owners, WorldPoint point)
        {
            var menu = new GenericMenu();
            for (var i = 0; i < owners.Length; i++)
            {
                var owner = owners[i];
                var name = owner.name.Replace('/', '∕');
                menu.AddItem(new GUIContent($"{i + 1}. {name}"), false, () => SelectPoint(owner, point));
            }

            menu.ShowAsContext();
        }

        private static void SelectPoint(WorldPointsCollection collection, WorldPoint point)
        {
            if (collection == null || point == null || !collection.Points.Contains(point))
                return;

            _pendingCollection = collection;
            _pendingPoint = point;
            if (Selection.activeGameObject == collection.gameObject)
                ToolManager.SetActiveContext<WorldPointsCollectionEditor>();
            else
                Selection.activeGameObject = collection.gameObject;
        }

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
            if (target is not WorldPointsCollection collection ||
                Selection.activeGameObject != collection.gameObject)
                return;

            if (ToolManager.activeContextType == typeof(GameObjectToolContext))
                ToolManager.SetActiveContext<WorldPointsCollectionEditor>();
        }

        public override void OnActivated()
        {
            var collection = _pendingCollection;
            var point = _pendingPoint;
            _pendingCollection = null;
            _pendingPoint = null;
            if (collection == null || target != collection || point == null || !collection.Points.Contains(point))
                return;

            _selectedPoint = point;
            SceneView.RepaintAll();
        }

        public override void OnToolGUI(EditorWindow window)
        {
            if (window is not SceneView view || target is not WorldPointsCollection collection)
                return;

            var input = Event.current;
            var deleteKey = input.type == EventType.KeyDown &&
                            input.keyCode is KeyCode.Delete or KeyCode.Backspace;
            var deleteCommand = (input.type is EventType.ValidateCommand or EventType.ExecuteCommand) &&
                                input.commandName is "Delete" or "SoftDelete";
            if ((deleteKey || deleteCommand) && !EditorGUIUtility.editingTextField && GUIUtility.hotControl == 0)
            {
                var point = _selectedPoint;
                var execute = input.type != EventType.ValidateCommand;
                input.Use();
                if (execute && point != null)
                {
                    _selectedPoint = null;
                    DeletePoint(point);
                }
                return;
            }

            if (input.type == EventType.Repaint || input.isMouse)
            {
                _pointerView = view;
                _pointerRay = HandleUtility.GUIPointToWorldRay(input.mousePosition);
                var point = PickPoint(collection.Points, input.mousePosition, view.camera);
                if (point != _hoveredPoint)
                {
                    _hoveredPoint = point;
                    view.Repaint();
                }
            }

            if (input.type == EventType.Repaint)
                DrawPointFeedback(view);

            var source = _connectionSource;
            if (source == null)
            {
                if (_selectedPoint != null)
                {
                    if (HandleLinkedPlacement(view, collection, input))
                        return;

                    DrawPositionHandle(_selectedPoint);
                }

                if (IsPlainLeftClick(input))
                {
                    if (_selectedPoint != _hoveredPoint)
                    {
                        _selectedPoint = _hoveredPoint;
                        SceneView.RepaintAll();
                    }

                    if (_hoveredPoint != null)
                        input.Use();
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

        private bool HandleLinkedPlacement(SceneView view, WorldPointsCollection collection, Event input)
        {
            if (input.modifiers != EventModifiers.Shift || Tools.viewToolActive || GUIUtility.hotControl != 0 ||
                EditorWindow.mouseOverWindow != view)
                return false;

            if (input.type == EventType.MouseMove)
                view.Repaint();

            var hovered = _hoveredPoint;
            var ray = HandleUtility.GUIPointToWorldRay(input.mousePosition);
            var canPlace = TryGetPlacementPosition(collection, view, ray, out var position);
            if (input.type == EventType.MouseDown && input.button == 0)
            {
                if (hovered != null)
                    ChangeConnection(_selectedPoint, hovered, oneWay: false, disconnect: false);
                else if (canPlace)
                    AddPoint(collection, position, _selectedPoint);

                input.Use();
            }
            else if (input.type == EventType.Repaint && hovered != _selectedPoint && (hovered != null || canPlace))
            {
                if (hovered != null)
                    position = hovered.transform.position;

                using (new Handles.DrawingScope(Color.cyan))
                {
                    Handles.DrawDottedLine(_selectedPoint.transform.position, position, 4f);
                    if (hovered == null)
                    {
                        Handles.DrawWireDisc(position, view.camera.transform.forward,
                            Mathf.Max(0.18f, HandleUtility.GetHandleSize(position) * 0.13f), 2f);
                    }
                }
            }

            return true;
        }

        private bool TryGetPlacementPosition(WorldPointsCollection collection, SceneView view, Ray ray, out Vector3 position)
        {
            var physicsScene = collection.gameObject.scene.GetPhysicsScene();
            if (physicsScene.IsValid() && physicsScene.Raycast(ray.origin, ray.direction, out var hit,
                    Mathf.Infinity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                position = hit.point;
                return true;
            }

            var map = collection.transform;
            var normal = map.up;
            if (view.orthographic)
            {
                var forward = view.camera.transform.forward;
                var rightAlignment = Mathf.Abs(Vector3.Dot(forward, map.right));
                var upAlignment = Mathf.Abs(Vector3.Dot(forward, map.up));
                var forwardAlignment = Mathf.Abs(Vector3.Dot(forward, map.forward));

                if (rightAlignment > upAlignment && rightAlignment >= forwardAlignment)
                    normal = map.right;
                else if (forwardAlignment > upAlignment)
                    normal = map.forward;
            }

            var planePosition = view.orthographic && _selectedPoint != null
                ? _selectedPoint.transform.position
                : map.position;
            var plane = new Plane(normal, planePosition);
            if (plane.Raycast(ray, out var distance))
            {
                position = ray.GetPoint(distance);
                return true;
            }

            position = default;
            return false;
        }

        private bool IsPointClick(Event input)
        {
            return _hoveredPoint != null && IsPlainLeftClick(input);
        }

        private static bool IsPlainLeftClick(Event input)
        {
            return input.type == EventType.MouseDown && input.button == 0 &&
                   input.modifiers == EventModifiers.None && !Tools.viewToolActive &&
                   GUIUtility.hotControl == 0;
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
            if (target is not WorldPointsCollection collection || _pointerView == null ||
                _pointerView != EditorWindow.mouseOverWindow)
                return;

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

            const string addLabel = "Add World Point Here";
            if (TryGetPlacementPosition(collection, _pointerView, _pointerRay, out var position))
            {
                menu.AppendAction(addLabel, _ => AddPoint(collection, position));
            }
            else
            {
                menu.AppendAction(addLabel, null, DropdownMenuAction.Status.Disabled);
            }
        }

        private static WorldPoint PickPoint(IEnumerable<WorldPoint> points, Vector2 mouse, Camera camera)
        {
            WorldPoint closest = null;
            var bestDistance = PickRadius * PickRadius;
            var bestDepth = float.PositiveInfinity;
            foreach (var point in points)
            {
                if (point == null || SceneVisibilityManager.instance.IsHidden(point.gameObject) ||
                    SceneVisibilityManager.instance.IsPickingDisabled(point.gameObject))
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

        private void DrawPointFeedback(SceneView view)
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
            var size = Mathf.Min(HandleUtility.GetHandleSize(position) * 0.5f, direction.magnitude * 0.25f);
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

        private void AddPoint(WorldPointsCollection collection, Vector3 position, WorldPoint source = null)
        {
            if (collection == null)
                return;

            var action = source == null ? "Add World Point" : "Add Connected World Point";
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

            if (source != null)
            {
                UpdateNeighbor(source, point, disconnect: false);
                UpdateNeighbor(point, source, disconnect: false);
            }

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
