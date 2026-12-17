using System.Runtime.CompilerServices;

// The package's runtime for game C# fills a data struct's grid from the match (PurrNet.Cheetah.Grids.cs's cells)
[assembly: InternalsVisibleTo("PurrNet.Cheetah.Runtime.CSharp")]
// The physics project's editor tests (unity/Physics) lay Unity's AnimatorStateInfo over the package's copy of it
// (PurrAnimator's IdentityAnimated)
[assembly: InternalsVisibleTo("Physics.EditorTests")]
