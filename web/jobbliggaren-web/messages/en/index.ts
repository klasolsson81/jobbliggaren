// English message catalog — mirrors the sv namespace tree key-for-key. English
// copy follows a plain, direct civic register (1177 / GOV.UK): "you", no
// blame, no marketing language, no em-dash.
import admin from "./admin.json";
import adminPreview from "./admin-preview.json";
import aktivitetsrapport from "./aktivitetsrapport.json";
import applications from "./applications.json";
import common from "./common.json";
import components from "./components.json";
import contentCvGranskning from "./content-cv-granskning.json";
import contentFaq from "./content-faq.json";
import contentLegal from "./content-legal.json";
import contentMatchning from "./content-matchning.json";
import contentTips from "./content-tips.json";
import errors from "./errors.json";
import fallback from "./fallback.json";
import feedback from "./feedback.json";
import information from "./information.json";
import guest from "./guest.json";
import insights from "./insights.json";
import jobads from "./jobads.json";
import landing from "./landing.json";
import matchsetup from "./matchsetup.json";
import metadata from "./metadata.json";
import oversikt from "./oversikt.json";
import pages from "./pages.json";
import publicjob from "./publicjob.json";
import resumes from "./resumes.json";
import settings from "./settings.json";
import statistik from "./statistik.json";
import validation from "./validation.json";

const messages = {
  admin,
  "admin-preview": adminPreview,
  aktivitetsrapport,
  applications,
  common,
  components,
  "content-cv-granskning": contentCvGranskning,
  "content-faq": contentFaq,
  "content-legal": contentLegal,
  "content-matchning": contentMatchning,
  "content-tips": contentTips,
  errors,
  fallback,
  feedback,
  information,
  guest,
  insights,
  jobads,
  landing,
  matchsetup,
  metadata,
  oversikt,
  pages,
  publicjob,
  resumes,
  settings,
  statistik,
  validation,
};

export default messages;
