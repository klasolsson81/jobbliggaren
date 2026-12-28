namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// The tests that start the CV reader or are read within a time run beside no other test of this project (#2556). Each
/// start is a process of its own at full load, and both these tests and others in the suite measure seconds.
/// </summary>
[CollectionDefinition("CvReaderProcess", DisableParallelization = true)]
public sealed class CvReaderProcessAlone;
