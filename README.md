

# **Doc Box** - API-Based Document Management System  

**Doc Box** is an API-based document management system designed to help companies securely share, store, and manage documents within their organization. It supports **version control**, **multiple document formats**, **real-time collaborative editing with ONLYOFFICE Document Server**, and **cloud storage** functionality.  

---

## 🚀 Features  

✔ **Centralized Repository** – Store all your documents in a single, secure location.  
✔ **Version Control** – Track document changes with built-in versioning.  
✔ **Advanced Document Search (Fuzzy Search)** – Quickly find documents using advanced fuzzy search algorithms.  
✔ **Access Control List (ACL)** – Manage user permissions for viewing or editing documents.  
✔ **Backup and Recovery** – Regular backups and easy recovery options to ensure data safety.  
✔ **Real-Time Sharing & Editing (ONLYOFFICE)** – Collaborate with team members by viewing and editing documents simultaneously via **ONLYOFFICE Document Server**.  
✔ **Archiving** – Archive old documents without cluttering your active workspace.  
✔ **Enhanced Privacy & Security (SHA256)** – Protect your documents with **SHA256 encryption** for top-level security.  

---

## 📌 Project Status  

🔹 **Current Phase:** Initial Development 🚧  
🔹 **Planned Features:** Additional security layers, AI-based document classification  

---

## 🛠 Prerequisites  

Before setting up **Doc Box**, ensure you have the following installed:  

✅ [.NET SDK](https://dotnet.microsoft.com/download) – Required for running the API.  
✅ [SQL Server](https://www.microsoft.com/en-us/sql-server/sql-server-downloads) – Database for storing documents and metadata.  
✅ [ONLYOFFICE Document Server](https://www.onlyoffice.com/document-server.aspx) (via [Docker](https://www.docker.com/)) – Required for real-time document viewing and collaborative editing.  
✅ [Git](https://git-scm.com/) – Version control system for managing code.  

---

## 🔧 Installation  

Follow these steps to set up **Doc Box** locally:  

### **1️⃣ Clone the Repository**  
```sh
git clone https://github.com/your-username/doc-box.git
cd doc-box
```

### **2️⃣ Configure the Database**  
- Open **SQL Server Management Studio (SSMS)** or use the **command line** to create a new database.  
- Update the **connection string** in `appsettings.json` with your SQL Server credentials:  
  ```json
  "ConnectionStrings": {
    "DefaultConnection": "Server=YOUR_SERVER;Database=DocBoxDB;User Id=YOUR_USER;Password=YOUR_PASSWORD;"
  }
  ```

### **3️⃣ Set Up ONLYOFFICE Document Server**  
- Run **ONLYOFFICE Document Server** using Docker with JWT authentication enabled:  
  ```sh
  docker run -i -t -d -p 80:80 \
    -e JWT_ENABLED=true \
    -e JWT_SECRET=YOUR_ONLYOFFICE_JWT_SECRET \
    onlyoffice/documentserver
  ```
- Update the **ONLYOFFICE** settings in `appsettings.json` to match your Document Server URL and JWT secret:  
  ```json
  "JwtSettings": {
    "OnlyOfficeSecret": "YOUR_ONLYOFFICE_JWT_SECRET"
  },
  "OnlyOffice": {
    "ServerUrl": "http://localhost:80"
  }
  ```

### **4️⃣ Restore Dependencies**  
```sh
dotnet restore
```

### **5️⃣ Run Migrations (EF Core)**  
```sh
dotnet ef database update
```

### **6️⃣ Start the Application**  
```sh
dotnet run
```
The API will now be available at `http://localhost:5000`  

---


## 📜 License  

This project is licensed under the **MIT License** – see the [LICENSE](LICENSE) file for details.  

---