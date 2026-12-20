// Upstream cleaning engine derived from FluentCleaner (MIT License)
// Copyright (c) 2026 A Belim app creation
// Modifications Copyright (c) 2026 MachXel Technologies

// netstandard2.0 lacks this marker type, the compiler needs it for records and init.
// Classic only, Modern compiles Core as source on net10 and has the real one, so it's not linked there
namespace System.Runtime.CompilerServices;

internal static class IsExternalInit;
