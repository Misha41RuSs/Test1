# Taxi Service Management App

A beautiful MAUI (Multi-platform App UI) application for managing a taxi service business. This app provides a comprehensive dashboard for managing clients, drivers, communications, and ratings.

## Features

### 🔐 Authentication
- Beautiful login page with username/password authentication
- Default credentials: `login` / `pass`
- Secure session management

### 📊 Main Dashboard
- **Left Panel**: Clients list with real-time status updates
- **Right Panel**: Drivers list with availability and ratings
- Add new clients and drivers dynamically
- Color-coded status indicators (Available, Busy, Offline, etc.)

### 💬 Communication System
- Real-time chat functionality with clients and drivers
- Message history and timestamps
- Intuitive chat interface with message bubbles
- Support for both client and driver communications

### ⭐ Rating System
- Comprehensive rating system for both clients and drivers
- Overall rating with 5-star system
- Category-based ratings:
  - Punctuality
  - Service Quality
  - Communication
- Comments section for detailed feedback
- Rating history and analytics

### 🎨 Modern UI Design
- Beautiful, modern interface with Material Design principles
- Consistent color scheme (Green theme for taxi service)
- Responsive design that works on all platforms
- Smooth animations and transitions
- Professional typography and spacing

## Technical Details

### Technology Stack
- **Framework**: .NET MAUI (Multi-platform App UI)
- **Language**: C# with XAML
- **Architecture**: MVVM pattern with data binding
- **Platforms**: Android, iOS, macOS, Windows

### Project Structure
```
Test2/
├── Views/
│   ├── LoginPage.xaml/cs          # Authentication page
│   ├── MainDashboardPage.xaml/cs  # Main dashboard with lists
│   ├── ChatPage.xaml/cs           # Chat functionality
│   └── RatingPage.xaml/cs         # Rating system
├── Models/
│   ├── Client.cs                  # Client data model
│   ├── Driver.cs                  # Driver data model
│   └── ChatMessage.cs            # Chat message model
├── AppShell.xaml/cs               # Navigation structure
└── MauiProgram.cs                 # App configuration
```

### Key Components

#### Models
- **Client**: Represents taxi service clients with contact info, status, and rating
- **Driver**: Represents taxi drivers with vehicle info, availability, and ratings
- **ChatMessage**: Handles chat communication with timestamps and styling

#### Views
- **LoginPage**: Secure authentication with beautiful UI
- **MainDashboardPage**: Central hub with client/driver management
- **ChatPage**: Real-time communication interface
- **RatingPage**: Comprehensive rating and feedback system

## Getting Started

### Prerequisites
- Visual Studio 2022 or Visual Studio for Mac
- .NET 8.0 SDK
- MAUI workload installed

### Installation
1. Clone the repository
2. Open the solution in Visual Studio
3. Restore NuGet packages
4. Build and run the application

### Running the App
1. Select your target platform (Android, iOS, Windows, macOS)
2. Press F5 or click Run
3. Use credentials: `login` / `pass` to access the dashboard

## Usage

### Login
- Enter username: `login`
- Enter password: `pass`
- Click Login to access the dashboard

### Managing Clients
- View all clients in the left panel
- Click the "+" button to add new clients
- Click the chat icon (💬) to communicate
- Click the star icon (⭐) to rate clients

### Managing Drivers
- View all drivers in the right panel
- Click the "+" button to add new drivers
- Click the chat icon (💬) to communicate
- Click the star icon (⭐) to rate drivers

### Chatting
- Select a client or driver to chat with
- Send messages in real-time
- View message history with timestamps

### Rating
- Rate overall experience (1-5 stars)
- Rate specific categories (Punctuality, Service, Communication)
- Add comments for detailed feedback
- Submit ratings for record keeping

## Future Enhancements

- Database integration for persistent data storage
- Real-time notifications
- GPS tracking and route optimization
- Payment processing integration
- Advanced analytics and reporting
- Multi-language support
- Push notifications for drivers and clients

## Contributing

This is a university project for Interface Design course. The application demonstrates modern mobile app development practices with MAUI framework.

## License

This project is created for educational purposes as part of university coursework.
