import { describe, expect, it } from "vitest";
import { createTranslator } from "next-intl";
import { makeResumeContentSchema } from "@/lib/actions/resume-schemas";
import svValidation from "../../../messages/sv/validation.json";
import { parsedContactDtoSchema } from "./parsed-resume";
import { personalInfoDtoSchema } from "./resumes";

const contact = { fullName: "Testa Testsson", email: null, phone: null, location: null };
const links = ["LinkedIn: testa-testsson"];

describe("profile links (#2356)", () => {
  it.each([personalInfoDtoSchema, parsedContactDtoSchema])(
    "are read as written, and may be missing from an older answer",
    (schema) => {
      expect(schema.parse({ ...contact, links }).links).toEqual(links);
      expect(schema.safeParse(contact).success).toBe(true);
      expect(schema.safeParse({ ...contact, links: null }).success).toBe(true);
    }
  );

  // The API reads a missing key as "unchanged"; an empty list would remove the user's links.
  it("are never sent by a form, so a save cannot remove them", () => {
    const t = createTranslator({
      locale: "sv",
      messages: { validation: svValidation },
      namespace: "validation",
    });
    const sent = makeResumeContentSchema(t).parse({
      personalInfo: { ...contact, links },
      experiences: [],
      educations: [],
      skills: [],
      summary: null,
    });

    expect(sent.personalInfo).not.toHaveProperty("links");
  });
});
