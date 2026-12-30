"""Mutate only the downloaded example, then verify the exported XLSX independently."""
import sys
import xml.etree.ElementTree as ET
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile

folder = Path(sys.argv[1])
ns = "{http://schemas.openxmlformats.org/spreadsheetml/2006/main}"


def cells(root):
    return {c.get("r"): c for c in root.iter(ns + "c")}


def check_report():
    with ZipFile(folder / "report.xlsx") as book:
        sheet = ET.fromstring(book.read("xl/worksheets/sheet1.xml"))
    data = cells(sheet)
    assert not list(sheet.iter(ns + "f"))
    assert data["A8"].find(".//" + ns + "t").text == "Север · Парк"
    assert "A9" not in data
    for ref, value in {"B3": 1, "B4": 32, "B5": 250, "B8": 32, "G8": 250}.items():
        assert float(data[ref].find(ns + "v").text) == value, ref


def variants():
    with ZipFile(folder / "example.xlsx") as book:
        parts = {name: book.read(name) for name in book.namelist()}
    sheet = "xl/worksheets/sheet1.xml"
    assert "D18" not in cells(ET.fromstring(parts[sheet]))
    for kind in ("missing", "orphan", "broken", "empty", "changed"):
        root = ET.fromstring(parts[sheet])
        data = cells(root)
        if kind == "orphan":
            data["E18"].clear()
        elif kind == "broken":
            data["E19"].find(ns + "v").text = "bad"
        elif kind == "empty":
            for ref, cell in data.items():
                if ref[0] >= "C":
                    cell.clear()
        elif kind == "changed":
            data["C29"].find(ns + "v").text = "49000"
        with ZipFile(folder / (kind + ".xlsx"), "w", ZIP_DEFLATED) as out:
            for name, payload in parts.items():
                if name == sheet:
                    if kind == "missing":
                        continue
                    payload = ET.tostring(root, encoding="utf-8")
                out.writestr(name, payload)


if sys.argv[2] == "prepare":
    variants()
else:
    check_report()
