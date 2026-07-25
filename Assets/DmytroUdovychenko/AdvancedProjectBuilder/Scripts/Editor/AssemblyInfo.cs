// ====================================================
// Advanced Project Builder Tool - Unity Plugin
// Author: Dmytro Udovychenko
// Contact: https://www.linkedin.com/in/dmytro-udovychenko/
// License: MIT
// © 2025 Dmytro Udovychenko. All rights reserved.
// ====================================================

using System.Runtime.CompilerServices;

// The EditMode test assembly calls the tool's internal members directly instead of reaching
// them through reflection, so a renamed member fails at compile time rather than at run time.
// This file ships inside the released package: the test assembly does not exist there, and a
// missing friend assembly is a no-op for the CLR.
[assembly: InternalsVisibleTo("AdvancedProjectBuilder.Editor.Tests")]
