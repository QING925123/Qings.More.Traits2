import argparse
from audit import build, dump, scan

parser = argparse.ArgumentParser()
parser.add_argument("--strict-registry", action="store_true", help="传递登记工具的 -Fail 退出码")
args = parser.parse_args()
index = build()
dump("TraitIndex", index)
raise SystemExit(scan(index, args.strict_registry))
