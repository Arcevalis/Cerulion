build:
	dotnet publish -c Release -r linux-x64 -p:AOT=true
install-system-wide: build
	ln -s ${PWD}/Publish/linux-x64_AOT/Cerulion /usr/local/bin
	mkdir -p /usr/share/icons/hicolor/256x256/apps
	cp Scripts/packageResources/Cerulion.png /usr/share/icons/hicolor/256x256/apps/Cerulion.png
	cp Assets/Misc/Cerulion.desktop /usr/share/applications/Cerulion.desktop
	gtk-update-icon-cache /usr/share/icons/hicolor
install-single-user: build
	ln -s ${PWD}/Publish/linux-x64_AOT/Cerulion ~/.local/bin
	mkdir -p ~/.local/share/icons/hicolor/256x256/apps/
	cp Scripts/packageResources/Cerulion.png ~/.local/share/icons/hicolor/256x256/apps/Cerulion.png
	cp Assets/Misc/Cerulion.desktop ~/.local/share/applications/Cerulion.desktop
	gtk-update-icon-cache /usr/share/icons/hicolor
create-appimage:
	./Scripts/buildAndPackageAppImage.sh
