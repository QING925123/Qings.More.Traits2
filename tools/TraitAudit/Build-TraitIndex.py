from audit import build, dump
index = build()
dump("TraitIndex", index)
print(len(index["traits"]), "traits")
