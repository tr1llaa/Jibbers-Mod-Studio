import pathlib,re,unittest
class Inventory(unittest.TestCase):
 def test_inventory(self):
  text=(pathlib.Path(__file__).resolve().parents[1]/'client-src/TweakInventory.cs').read_text(encoding='utf8')
  groups={g:re.findall(r'"(\w+)"',fields) for g,fields in re.findall(r'\("(\w+Tweak)",new\[\]\{([^}]+)\}\)',text)}
  self.assertEqual(len(groups),15);self.assertEqual(sum(map(len,groups.values())),167)
  self.assertTrue(all(len(x)==len(set(x)) for x in groups.values()))
  self.assertEqual(len(groups['JibTweak']),17)
  self.assertTrue(set('railBalance magnetMinDot turnSpeed tipIgnore centerStrength centerDamping maxCenterAccel uprightStrength uprightDamping maxTorque leanAngle leanSpeed exitDamping exitTime'.split())<=set(groups['JibTweak']))
  self.assertTrue({'butterSpinSpeed','butterTurnSpeed','revertTurnSpeed'}<=set(groups['SteeringTweak']))
if __name__=='__main__':unittest.main()
