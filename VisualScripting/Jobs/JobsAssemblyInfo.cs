using System.Runtime.CompilerServices;

// The translator is internal: the SDK's editor code (graph checks) and its tests reach it through these.
[assembly: InternalsVisibleTo("BS.SDKEditor")]
[assembly: InternalsVisibleTo("BS.SDKEditor.Tests")]
