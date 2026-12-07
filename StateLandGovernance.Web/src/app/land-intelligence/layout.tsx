import type { ReactNode } from "react";
import { LandIntelligenceAuthGate } from "@/modules/component-01-land-intelligence/components/LandIntelligenceAuthGate";

export default function Component01Layout({
  children,
}: {
  children: ReactNode;
}) {
  return <LandIntelligenceAuthGate>{children}</LandIntelligenceAuthGate>;
}