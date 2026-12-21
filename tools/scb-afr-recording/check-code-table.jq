# A code table is a list of codes with their plain-text names, and nothing else.
type == "array"
and length > 0
and all(.[];
  type == "object"
  and ((keys - ["kod", "klartext"]) == [])
  and (.kod | type == "string" or type == "number")
  and (.klartext | type == "string" or type == "null"))
