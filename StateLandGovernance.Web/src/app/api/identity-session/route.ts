import { NextRequest, NextResponse } from "next/server";
import { governanceCookie } from "@/modules/component-04/services/governanceRouteAccess";

// Counterpart of /api/c4-session for sign-out: removes the HttpOnly C4 admission cookie. Same-origin only.
export async function DELETE(request: NextRequest) {
  if (request.headers.get("origin") !== request.nextUrl.origin && request.headers.get("origin") !== null) return new NextResponse(null, { status: 403 });
  const response = new NextResponse(null, { status: 204, headers: { "Cache-Control": "no-store" } });
  response.cookies.set(governanceCookie, "", { httpOnly: true, sameSite: "strict", secure: request.nextUrl.protocol === "https:", path: "/component-04", maxAge: 0 });
  return response;
}
