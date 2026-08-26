using Xunit;

// Graphic, Graphic2GCode ve GcodeDefaults statik durum tutuyor.
// Testler paralel çalışırsa birbirlerinin ara durumunu bozarlar.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
