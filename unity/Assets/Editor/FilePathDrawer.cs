using UnityEngine;
using UnityEditor;
using System.IO;

[CustomPropertyDrawer(typeof(FilePathAttribute))]
public class FilePathDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        if (property.propertyType != SerializedPropertyType.String)
        {
            EditorGUI.LabelField(position, label.text, "必须使用 string 类型");
            return;
        }

        EditorGUI.BeginProperty(position, label, property);

        Rect textFieldRect = new Rect(position.x, position.y, position.width, position.height);
        Event evt = Event.current;
        bool isDragging = false;

        // 处理拖拽事件
        if (textFieldRect.Contains(evt.mousePosition))
        {
            if (evt.type == EventType.DragUpdated)
            {
                if (DragAndDrop.paths != null && DragAndDrop.paths.Length > 0)
                {
                    FilePathAttribute attr = attribute as FilePathAttribute;
                    string path = DragAndDrop.paths[0];
                    // 检查后缀名是否正确
                    if (string.IsNullOrEmpty(attr.extension) || path.EndsWith("." + attr.extension, System.StringComparison.OrdinalIgnoreCase))
                    {
                        DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                        isDragging = true; // 开启高亮提示
                    }
                    else
                    {
                        DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
                    }
                }
                evt.Use();
            }
            else if (evt.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                if (DragAndDrop.paths != null && DragAndDrop.paths.Length > 0)
                {
                    // 核心：只提取文件名，忽略前面的路径
                    property.stringValue = Path.GetFileName(DragAndDrop.paths[0]);
                    GUI.changed = true;
                }
                evt.Use();
            }
        }

        // 绘制输入框（如果正在拖拽，背景变绿提示）
        Color originalColor = GUI.backgroundColor;
        if (isDragging) GUI.backgroundColor = new Color(0.5f, 1f, 0.5f); 
        
        property.stringValue = EditorGUI.TextField(textFieldRect, label, property.stringValue);
        
        GUI.backgroundColor = originalColor;
        EditorGUI.EndProperty();
    }
}