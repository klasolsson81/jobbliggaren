# The dataset information is the API's name and the date of SCB's latest update, and nothing else.
type == "object"
and ((keys - ["apiNamn", "senasteUppdateringsDatum"]) == [])
and (.senasteUppdateringsDatum | type == "string")
