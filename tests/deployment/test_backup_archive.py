"""Security checks for the local rehearsal archive reader; no real banking data."""
import io
import os
from pathlib import Path
import subprocess
import tarfile
import tempfile
import unittest

READER = Path(__file__).resolve().parents[2] / "deploy/tasks/unpack-backup.py"
FILES = ["database.dump", "manifest", "admin-password", "migrator-password", "app-password",
         "app-connection", "migrator-connection", "certificate-password", "sepa-key", "data-protection.pfx"]


def archive(entries):
    output = io.BytesIO()
    with tarfile.open(fileobj=output, mode="w") as stream:
        for name, kind in entries:
            data = b"format=comunitapp-lab-v1\n" if name == "manifest" else b"fictitious"
            info = tarfile.TarInfo("./" + name)
            if kind == "link":
                info.type = tarfile.SYMTYPE
                info.linkname = "../../outside"
                stream.addfile(info)
            else:
                info.size = len(data)
                stream.addfile(info, io.BytesIO(data))
    return output.getvalue()


class BackupArchiveTests(unittest.TestCase):
    def run_reader(self, payload, expected_success):
        with tempfile.TemporaryDirectory() as directory:
            result = subprocess.run(["python3", str(READER), directory], input=payload, capture_output=True)
            self.assertEqual(result.returncode == 0, expected_success, result.stderr.decode())
            if expected_success:
                self.assertEqual(set(os.listdir(directory)), set(FILES))
                self.assertEqual((Path(directory) / "data-protection.pfx").stat().st_mode & 0o777, 0o644)
                self.assertEqual((Path(directory) / "database.dump").stat().st_mode & 0o777, 0o600)

    def test_complete_known_files(self):
        self.run_reader(archive([(name, "file") for name in FILES]), True)

    def test_path_traversal(self):
        self.run_reader(archive([("../outside", "file")]), False)

    def test_symlink(self):
        self.run_reader(archive([("database.dump", "link")]), False)

    def test_duplicate_entry(self):
        self.run_reader(archive([("database.dump", "file")] * 2), False)

    def test_incomplete(self):
        self.run_reader(archive([("database.dump", "file")]), False)

    def test_oversized_header(self):
        info = tarfile.TarInfo("database.dump")
        info.size = 512 * 1024 * 1024 + 1
        self.run_reader(info.tobuf() + b"\0" * 1024, False)


if __name__ == "__main__":
    unittest.main()
