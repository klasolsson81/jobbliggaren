# Reduces one page of juridiskaenheter/juridiskform/{kod}/full before it is stored in the repository.
#
# The fields a register row can carry a person's contact details in (tel, epost, and every field of
# postAdress, where a c/o line may name someone) lose their values. The key stays and so does the JSON
# type: a string becomes "REDUCED", a number 0, and null stays null. Nothing else is changed, so the
# page still has the shape SCB sent.

def mask:
  if type == "string" then "REDUCED"
  elif type == "number" then 0
  elif type == "object" then map_values(mask)
  elif type == "array" then map(mask)
  else .
  end;

def mask_field($name):
  if type == "object" and has($name) then .[$name] |= mask else . end;

.jes |= map(mask_field("tel") | mask_field("epost") | mask_field("postAdress"))
