# A count answer is exactly a whole number and the path SCB echoes back.
type == "object"
and (keys == ["count", "path"])
and (.count | type == "number" and . >= 0 and . == floor)
and (.path | type == "string")
