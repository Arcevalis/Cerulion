# Self-contained by default: a NativeAOT publish cannot compile script code at
# run time, so scripts would load as declarations only. `just build-aot` makes
# the smaller, faster artifact for a machine that does not run scripted mods.
build:
	dotnet publish -c Release -r linux-x64 -p:SelfContainedRelease=true
build-aot:
	dotnet publish -c Release -r linux-x64 -p:AOT=true
install-system-wide: build
	ln -s ${PWD}/Publish/linux-x64_SelfContained/Cerulion /usr/local/bin
	mkdir -p /usr/share/icons/hicolor/256x256/apps
	cp Scripts/packageResources/Cerulion.png /usr/share/icons/hicolor/256x256/apps/Cerulion.png
	cp Assets/Misc/Cerulion.desktop /usr/share/applications/Cerulion.desktop
	gtk-update-icon-cache /usr/share/icons/hicolor
install-single-user: build
	ln -s ${PWD}/Publish/linux-x64_SelfContained/Cerulion ~/.local/bin
	mkdir -p ~/.local/share/icons/hicolor/256x256/apps/
	cp Scripts/packageResources/Cerulion.png ~/.local/share/icons/hicolor/256x256/apps/Cerulion.png
	cp Assets/Misc/Cerulion.desktop ~/.local/share/applications/Cerulion.desktop
	gtk-update-icon-cache /usr/share/icons/hicolor
create-appimage:
	./Scripts/buildAndPackageAppImage.sh
