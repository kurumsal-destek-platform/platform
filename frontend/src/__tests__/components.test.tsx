// @vitest-environment jsdom
import { useState } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import CodeInput from "../components/CodeInput";
import DynamicForm from "../components/DynamicForm";
import type { FormField } from "../api";
import type { Answers } from "../forms";

afterEach(cleanup);

function Code({ done }: { done: (c: string) => void }) {
  const [v, setV] = useState("");
  return <CodeInput value={v} onChange={setV} onComplete={done} />;
}

describe("CodeInput", () => {
  it("altı rakam yazılınca kendiliğinden gönderir", async () => {
    const done = vi.fn();
    render(<Code done={done} />);
    await userEvent.keyboard("123456");
    expect(done.mock.calls).toEqual([["123456"]]);
  });
  it("yapıştırılan kod kutulara dağılır", async () => {
    const done = vi.fn();
    render(<Code done={done} />);
    await userEvent.paste("987 654");
    expect(done).toHaveBeenCalledWith("987654");
    expect((screen.getByLabelText("6. rakam") as HTMLInputElement).value).toBe("4");
  });
  it("geri tuşu son rakamı siler, harf yazılmaz", async () => {
    render(<Code done={vi.fn()} />);
    await userEvent.keyboard("12a{Backspace}3");
    expect(screen.getAllByRole("textbox").map((x) => (x as HTMLInputElement).value).join("")).toBe("13");
  });
});

const fields = [
  { key: "ad", label: "Lisans adı", type: "text", required: true, help: "Örn. Figma" },
  { key: "sure", label: "Süre", type: "select", required: true, options: ["1 ay", "1 yıl"] },
  { key: "adet", label: "Adet", type: "number", required: false },
  { key: "kural", label: "Kuralları okudum", type: "checkbox", required: true },
] as FormField[];

function Form({ onValues, errors }: { onValues: (v: Answers) => void; errors?: Record<string, string> }) {
  const [v, setV] = useState<Answers>({});
  return <DynamicForm fields={fields} values={v} errors={errors} onChange={(n) => { setV(n); onValues(n); }} />;
}

describe("DynamicForm", () => {
  it("şemadaki alanları çizer ve cevapları toplar", async () => {
    const got = vi.fn();
    render(<Form onValues={got} />);
    await userEvent.type(screen.getByLabelText(/Lisans adı/), "Figma");
    await userEvent.type(screen.getByLabelText(/Adet/), "3x");
    await userEvent.click(screen.getByLabelText(/Kuralları okudum/));
    await userEvent.click(screen.getByLabelText(/Süre/));
    await userEvent.click(screen.getByRole("option", { name: "1 yıl" }));
    expect(got).toHaveBeenLastCalledWith({ ad: "Figma", adet: "3", kural: "true", sure: "1 yıl" });
    expect(screen.getByText("Örn. Figma")).toBeTruthy();
  });
  it("hata alana bağlanır", () => {
    render(<Form onValues={vi.fn()} errors={{ ad: "Bu alan gerekli." }} />);
    const input = screen.getByLabelText(/Lisans adı/);
    expect(input.getAttribute("aria-invalid")).toBe("true");
    expect(document.getElementById(input.getAttribute("aria-describedby")!)?.textContent).toBe("Bu alan gerekli.");
  });
});
