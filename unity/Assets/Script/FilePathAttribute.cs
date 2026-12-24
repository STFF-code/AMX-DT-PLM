using UnityEngine;

public class FilePathAttribute : PropertyAttribute 
{
    public string extension; // 限制后缀名
    public FilePathAttribute(string ext = "") { extension = ext; }
}