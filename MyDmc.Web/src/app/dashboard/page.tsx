"use client";

import React from "react";
import DashboardClient from "../../components/dashboard/DashboardClient";
import { withAuth } from "@/context/AuthContext";

function DashboardPage() {
  return (
    <div className="h-full w-full">
      <DashboardClient />
    </div>
  );
}

export default withAuth(DashboardPage, { roles: ['Administrator', 'TourAdmin', 'Manager'] });
