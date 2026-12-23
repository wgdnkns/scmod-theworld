import os
import shutil
import sys
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
MOD_DIR = os.path.dirname(HERE)
PKG = os.path.join(MOD_DIR, "package")
WORKSPACE = os.path.dirname(MOD_DIR)
GAME_DIR = r"C:\Users\15738\Desktop\[Windows]SurvivalcraftAPI_1.9.6"
OUT_SCMOD = os.path.join(WORKSPACE, "替身世界.scmod")


class Utf8Info(zipfile.ZipInfo):
    # zipfile 在写入前会重置 flag_bits，须在生成文件头时设置。
    def _encodeFilenameFlags(self):
        return self.filename.encode('utf-8'), self.flag_bits | 0x800


def pack(install=True):
    if not os.path.isdir(PKG):
        raise SystemExit("package folder missing: " + PKG)
    dll = os.path.join(MOD_DIR, "bin", "Release", "TheWorldMod.dll")
    if os.path.exists(dll):
        shutil.copyfile(dll, os.path.join(PKG, "TheWorldMod.dll"))
        print("copied dll")
    else:
        print("warning: built dll not found, using existing package dll:", dll)
    if os.path.exists(OUT_SCMOD):
        os.remove(OUT_SCMOD)
    files = []
    for root, dirs, names in os.walk(PKG):
        for n in names:
            full = os.path.join(root, n)
            rel = os.path.relpath(full, PKG).replace("\\", "/")
            files.append((full, rel))
    files.sort(key=lambda x: x[1])
    with zipfile.ZipFile(OUT_SCMOD, "w", zipfile.ZIP_DEFLATED) as z:
        for full, rel in files:
            info = Utf8Info(rel)
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            with open(full, "rb") as fp:
                z.writestr(info, fp.read())
    print("packed", OUT_SCMOD, len(files), "files,", os.path.getsize(OUT_SCMOD), "bytes")
    if install:
        mods_dir = os.path.join(GAME_DIR, "Mods")
        os.makedirs(mods_dir, exist_ok=True)
        target = os.path.join(mods_dir, os.path.basename(OUT_SCMOD))
        shutil.copyfile(OUT_SCMOD, target)
        print("installed", target)


if __name__ == "__main__":
    pack(install="--no-install" not in sys.argv)
