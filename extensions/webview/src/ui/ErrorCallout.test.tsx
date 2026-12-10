import { render, screen } from "@testing-library/preact";
import { describe, expect, it } from "vitest";
import { ErrorCallout } from "./ErrorCallout";

describe("ErrorCallout", () => {
  it("labels a blocking problem as an error, announced as an alert", () => {
    render(<ErrorCallout title="2 rule files with problems." />);
    expect(screen.getByRole("alert").textContent).toContain("Error 2 rule files with problems.");
  });

  it("labels problems that don't stop anything as a warning, without an alert", () => {
    render(<ErrorCallout title="1 rule file with problems." level="warning" />);
    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.getByRole("status").textContent).toContain("Warning 1 rule file with problems.");
  });
});
