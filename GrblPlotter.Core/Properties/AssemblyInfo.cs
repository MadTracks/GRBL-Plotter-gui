using System.Reflection;
using System.Runtime.CompilerServices;

[assembly: AssemblyTitle("GrblPlotter.Core")]
[assembly: AssemblyDescription("Import motoru - UI'dan bagimsiz")]
[assembly: AssemblyVersion("1.8.1.0")]

// Core icinde 38 tip internal. Ayrimin amaci Core -> uygulama yonunu kesmekti;
// o yonu derleyici zorluyor (bu projede System.Windows.Forms referansi yok).
// Ters yonu acmak 38 tipin erisilebilirligini degistirmekten daha az riskli.
[assembly: InternalsVisibleTo("GRBL-Plotter")]
[assembly: InternalsVisibleTo("GrblPlotter.Tests")]