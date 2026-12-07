#!/bin/sh

# This builds a generic app dir that might be a basis for distributing as a DEB or RPM, packaging into a tarball, making an AppImage, etc.
# Some of the contents will need to be _deleted_ for some of these scenarios--for example, the contents of /usr/lib are needed for AppImage,
# but should not be in a DEB or RPM.

startdir=$PWD;
scriptdir=$(dirname $0);
cd $scriptdir;

# The app dir is assembled at the repository root (the script cds there below), not
# beside this script. Cleaning the wrong path leaves the files of a previous
# PUBLISH_PROFILE behind, so an AppImage can carry the AOT build's leftovers (or the
# other way round) even though the packager just published the other profile.
rm -rf ../AppDir;

# Self-contained, not AOT: a NativeAOT publish cannot compile script code at run
# time, so a packaged AOT build loads ZScript declarations only. Set
# PUBLISH_PROFILE=AOT to build that smaller, faster artifact instead.
PUBLISH_PROFILE=${PUBLISH_PROFILE:-SelfContained}
if [ "$PUBLISH_PROFILE" = "AOT" ]; then
    publishArgs="-p:AOT=true";
    publishDir="Publish/linux-x64_AOT";
else
    publishArgs="-p:SelfContainedRelease=true";
    publishDir="Publish/linux-x64_SelfContained";
fi

# Do build
cd ../Client
if ! (dotnet publish -c Release -r linux-x64 $publishArgs); then
    echo 'Build failed!';
    exit 1;
fi

# Copy executable and support files
cd ..
echo "Copying files to AppDir/ from $publishDir";
mkdir -p AppDir/usr/bin;
cp $publishDir/Cerulion AppDir/usr/bin;

mkdir -p AppDir/usr/share/Cerulion;
cp -r $publishDir/* AppDir/usr/share/Cerulion;
rm AppDir/usr/share/Cerulion/Cerulion;

# Copy all transitive dependencies; patch Cerulion ELF to use copied lib dir
mkdir -p AppDir/usr/lib;
ldd $publishDir/Cerulion | awk 'NF == 4 { system("cp " $3 " AppDir/usr/lib") }';
rm AppDir/usr/lib/libm.so.*;
rm AppDir/usr/lib/libc.so.*;
patchelf --force-rpath --set-rpath '$ORIGIN'/../usr/lib AppDir/usr/bin/Cerulion

mkdir -p AppDir/usr/share/applications
cp Assets/Misc/Cerulion.desktop AppDir/usr/share/applications

mkdir -p AppDir/usr/share/pixmaps
cp Scripts/packageResources/Cerulion.png AppDir/usr/share/pixmaps

cd $startdir;
