"""Remove Java 9 multi-release classes before Android's R8 compilation."""
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED

root = Path(__file__).resolve().parent.parent
target = root / "build/android/bcprov-android.jar"
with ZipFile(root / "vendor/android/bcprov-jdk18on-1.83.jar") as source, ZipFile(target, "w", ZIP_DEFLATED) as output:
    for entry in source.infolist():
        if entry.filename.endswith(".class") and not entry.filename.startswith("META-INF/") and entry.filename != "module-info.class":
            output.writestr(entry.filename, source.read(entry))
