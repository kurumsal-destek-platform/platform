import { PASSWORD_RULES } from "./api";

export const passwordOk = (p: string) => PASSWORD_RULES.every((r) => r.test(p));
