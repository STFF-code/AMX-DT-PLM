using UnityEngine;

/// <summary>标记一个文件路径字符串字段（按扩展名在 Inspector 中提供文件选择）。</summary>
public class FilePathAttribute : PropertyAttribute
{
    public string extension;
    public FilePathAttribute(string ext = "") { extension = ext; }
}
