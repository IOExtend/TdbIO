namespace TdbIO.Internal;

internal readonly record struct BoltFacePassage(ModelVector3D First, ModelVector3D Second,
    ModelVector3D? FirstFaceNormal, ModelVector3D? SecondFaceNormal,
    ModelBoltPassageSource Source = ModelBoltPassageSource.BaseGeometry);
