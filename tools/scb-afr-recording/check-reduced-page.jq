# A reduced page, as it will be committed: everything asked of the raw page, and no value left under
# tel, epost or postAdress. A leaf there is "REDUCED", 0, null or a boolean.
include "check-page-rows";

def reduced_leaf:
  if type == "object" then all(.[]; reduced_leaf)
  elif type == "array" then all(.[]; reduced_leaf)
  else . == "REDUCED" or . == 0 or . == null or type == "boolean"
  end;

page_is_well_formed($form)
and all(.jes[];
  (if has("tel") then .tel | reduced_leaf else true end)
  and (if has("epost") then .epost | reduced_leaf else true end)
  and (if has("postAdress") then .postAdress | reduced_leaf else true end))
