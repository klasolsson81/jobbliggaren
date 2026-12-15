# Shared by check-page.jq and check-reduced-page.jq: what a page of
# juridiskaenheter/juridiskform/{kod}/full must be, before and after the reduction.
#
# Every row must be a legal entity of the legal form that was asked for: its own jurform, an org.nr
# that is not personnummer-shaped (third digit 2 or above), and a peOrgNr with the legal-entity prefix
# 16. A row may carry only the members SCB's contract names. A page SCB misroutes, or one holding a
# natural person's row, fails here and is never written.
def row_members: [
  "aeAnt", "agKat", "anstKl", "arbGivStat", "bolStat", "epost", "epostSparrTyp", "expImp",
  "fSkattStat", "foretagsnamn", "foretagsnamnAnt", "ftgStat", "jurform", "kommunSate", "lanSate",
  "momsStat", "namn", "naringsgrenar", "omsAr", "omsKl", "orgNr", "peOrgNr", "postAdress",
  "privPubl", "regDat", "reklamSparrTyp", "sektor", "slutDat", "startDat", "tel", "telefonSparrTyp"];

def page_is_well_formed($form):
  type == "object"
  and ((keys - ["jes", "pagination"]) == [])
  and (.jes | type == "array")
  and (.pagination | type == "object" and ((keys - ["hasMore", "limit", "nextCursorId"]) == []))
  and (.pagination.nextCursorId | . == null or (type == "number" and . >= 0 and . == floor))
  and all(.jes[];
    type == "object"
    and ((keys - row_members) == [])
    and .jurform == $form
    and (.orgNr | type == "string" and test("^[0-9]{2}[2-9][0-9]{7}$"))
    and (.peOrgNr | type == "string" and test("^16[0-9]{10}$")));
