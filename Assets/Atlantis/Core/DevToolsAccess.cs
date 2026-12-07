#if UNITY_EDITOR || ATLANTIS_DEV
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Atlantis.DevTools")]
#endif
#if UNITY_EDITOR
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Atlantis.Tests.EditMode")]
#endif
